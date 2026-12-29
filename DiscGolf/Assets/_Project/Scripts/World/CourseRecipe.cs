using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>The kind of place a hole is played through. Each has its own scenery and shot-makers.</summary>
    public enum Area
    {
        Meadow,       // granite-walled meadow, a sandstone arch
        RedRock,      // red sandstone hoodoos and a double arch
        Pool,         // a rock window over a turquoise pool fed by a fall
        Sequoia,      // a grove of giant sequoias with gaps to thread
        Stream,       // across the river on a footbridge, mossy boulders
        SlotCanyon,   // between high striped sandstone walls, shafts of light
        DesertRiver,  // saguaros and sand along the water
        Falls,        // tiered falls with mist and a rainbow, a rock tunnel
        Overlook,     // the finish, looking out over the lake
    }

    /// <summary>The main shot-maker in a hole's lane.</summary>
    public enum Centrepiece { None, Arch, DoubleArch, Window, Tunnel, TreeGap, Bridge, Erratics, Gateway }

    /// <summary>
    /// One hole: where it is, how long, what it plays through. Positions are in course space
    /// (metres, x right, z ahead from the first tee, which is the origin).
    /// </summary>
    [Serializable]
    public class HoleRecipe
    {
        public int Number = 1;
        public Area Area = Area.Meadow;
        public Centrepiece Centrepiece = Centrepiece.Arch;
        [Tooltip("Tee to basket, m.")]
        public float Length = 60f;
        public int Par = 3;
        [Range(0, 6)] public int Boulders = 3;
        public bool GuardBoulder;
        [Tooltip("Which side of the line side features go (falls, pool rock): +1 right, -1 left. Set by the layout, away from the walk to the next tee.")]
        public float FeatureSide = 1f;
        public Vector2 Tee;
        public Vector2 Basket;

        public Vector3 Tee3 => new Vector3(Tee.x, 0f, Tee.y);
        public Vector3 Basket3 => new Vector3(Basket.x, 0f, Basket.y);
        public Vector2 Direction => (Basket - Tee).normalized;

        public static int ParFor(float length) => length < 62f ? 3 : length < 98f ? 4 : 5;
    }

    /// <summary>
    /// A course of connected holes through the valley: the next tee is a short walk past the last
    /// basket. This is what the world generator plays to (fairways, areas, shot-makers) and the
    /// shape a described course will be turned into later: a person's words fill in the areas,
    /// lengths and shot-makers, the layout and the landscape follow. JsonUtility-friendly.
    /// </summary>
    [Serializable]
    public class CourseRecipe
    {
        public string Name = "The Valley Nine";
        public List<HoleRecipe> Holes = new List<HoleRecipe>();
        [Tooltip("Fairway half width, m (kept flat and clear).")]
        public float FairwayHalfWidth = 11f;
        [Tooltip("Walk from a basket to the next tee, m.")]
        public float WalkToNextTee = 10f;

        public HoleRecipe Hole(int number)
        {
            foreach (var h in Holes) if (h.Number == number) return h;
            return Holes.Count > 0 ? Holes[Mathf.Clamp(number - 1, 0, Holes.Count - 1)] : null;
        }

        /// <summary>
        /// The standard nine: one of each area, in an order that tells a little story from the
        /// meadow where you arrive to the overlook at the end, with lengths 2 to 3 times a short
        /// real hole and shot-makers to match each place.
        /// </summary>
        public static CourseRecipe Nine(int seed)
        {
            var r = new System.Random(seed);
            float F(float a, float b) => a + (float)r.NextDouble() * (b - a);
            var c = new CourseRecipe();
            void Add(Area a, Centrepiece cp, float min, float max, int boulders, bool guard)
                => c.Holes.Add(new HoleRecipe { Number = c.Holes.Count + 1, Area = a, Centrepiece = cp, Length = F(min, max), Boulders = boulders, GuardBoulder = guard });
            Add(Area.Meadow, Centrepiece.Erratics, 48f, 60f, 3, false);
            Add(Area.RedRock, Centrepiece.DoubleArch, 60f, 80f, 4, false);
            Add(Area.Pool, Centrepiece.Window, 45f, 58f, 2, true);
            Add(Area.Sequoia, Centrepiece.TreeGap, 70f, 95f, 2, false);
            Add(Area.Stream, Centrepiece.Bridge, 55f, 75f, 3, false);
            Add(Area.SlotCanyon, Centrepiece.None, 65f, 85f, 2, false);
            Add(Area.DesertRiver, Centrepiece.Arch, 85f, 110f, 3, true);
            Add(Area.Falls, Centrepiece.Gateway, 55f, 70f, 3, false);
            Add(Area.Overlook, Centrepiece.Window, 70f, 95f, 4, true);
            return c;
        }

        /// <summary>
        /// Lay the holes out as a winding route up the valley: from the first tee at the origin
        /// heading +z, each hole turns a little, and the route swings back before it would leave
        /// the valley floor or the generated land.
        /// </summary>
        public void Layout(WorldRecipe world, int seed)
        {
            var r = new System.Random(seed * 31 + 7);
            float halfX = world.ValleyHalfWidth * 0.62f;
            float maxZ = world.ValleyLength * 0.78f;
            Vector2 tee = Vector2.zero;
            float heading = 0f;     // degrees from +z, positive to the right
            float sweep = r.NextDouble() < 0.5 ? 1f : -1f;
            foreach (var h in Holes)
            {
                h.Par = HoleRecipe.ParFor(h.Length);
                float turn = (15f + (float)r.NextDouble() * 30f) * sweep;
                if (h.Number == 1) turn = 0f;
                float trial = heading + turn;
                Vector2 basket = tee + Dir(trial) * h.Length;
                // Swing back toward the middle and keep going up the valley.
                if (Mathf.Abs(basket.x) > halfX || basket.y > maxZ || basket.y < -30f)
                {
                    sweep = -sweep;
                    trial = heading - turn * 1.4f;
                    basket = tee + Dir(trial) * h.Length;
                }
                if (Mathf.Abs(basket.x) > halfX) { trial = Mathf.MoveTowards(trial, basket.x > 0 ? -60f : 60f, 50f); basket = tee + Dir(trial) * h.Length; }
                if (basket.y > maxZ) { trial = trial > 0f ? 110f : -110f; basket = tee + Dir(trial) * h.Length; }
                heading = Mathf.Clamp(trial, -150f, 150f);
                h.Tee = tee;
                h.Basket = basket;
                // Alternate the swing so the route snakes.
                if (r.NextDouble() < 0.55) sweep = -sweep;
                // Side features go opposite the walk to the next tee (the walk turns toward +sweep).
                h.FeatureSide = -sweep;
                tee = basket + Dir(heading + 35f * sweep) * WalkToNextTee;
            }
        }

        static Vector2 Dir(float degrees) { float a = degrees * Mathf.Deg2Rad; return new Vector2(Mathf.Sin(a), Mathf.Cos(a)); }

        /// <summary>Distance from a point (course space, x/z) to a hole's fairway line, and how far along it is (0 tee, 1 basket).</summary>
        public static float DistanceToFairway(HoleRecipe h, float x, float z, out float along)
        {
            Vector2 p = new Vector2(x, z), a = h.Tee, b = h.Basket, ab = b - a;
            along = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            return Vector2.Distance(p, a + ab * along);
        }

        /// <summary>The nearest hole to a point, and the distance to its fairway.</summary>
        public HoleRecipe Nearest(float x, float z, out float distance, out float along)
        {
            HoleRecipe best = null; distance = float.MaxValue; along = 0f;
            foreach (var h in Holes)
            {
                float d = DistanceToFairway(h, x, z, out float t);
                if (d < distance) { distance = d; best = h; along = t; }
            }
            return best;
        }

        public string Describe()
        {
            var sb = new System.Text.StringBuilder($"{Name}: ");
            int par = 0;
            foreach (var h in Holes) { par += h.Par; sb.Append($"{h.Number} {h.Area} {h.Length:0} m par {h.Par}; "); }
            sb.Append($"par {par}");
            return sb.ToString();
        }
    }
}
