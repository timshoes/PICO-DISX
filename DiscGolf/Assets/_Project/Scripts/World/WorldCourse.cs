using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>
    /// The course part of the world: the nine holes of a <see cref="CourseRecipe"/> are designed
    /// first, then the land is shaped and dressed around them. Fairways are kept open and level,
    /// each hole's area gets its own ground, scenery and water (a turquoise pool under a fall, a
    /// creek with a footbridge, a slot canyon, tiered falls, sequoias, hoodoos, saguaros), and the
    /// shot-makers go in each lane. Paths lead from each basket to the next tee.
    /// </summary>
    public partial class WorldGenerator
    {
        [Header("Course")]
        [Tooltip("The holes to build the world around. Empty: the standard nine, laid out from the seed.")]
        public CourseRecipe Course = new CourseRecipe();
        [Tooltip("Shot-makers in each lane (arches, tunnels, windows, bank boulders).")]
        public LaneFeatures Features;
        public Material LightShaftMaterial;

        bool HasCourse => Course != null && Course.Holes.Count > 0;
        Material _poolMaterial;

        void PrepareCourse()
        {
            if (Course == null || Course.Holes.Count == 0) Course = CourseRecipe.Nine(Recipe.Seed);
            Course.Layout(Recipe, Recipe.Seed);
            // Side features (the pool's rock, the falls knoll) go on the side away from the river.
            if (HasRiver)
                foreach (var h in Course.Holes)
                {
                    if (h.Area != Area.Pool && h.Area != Area.Falls) continue;
                    Vector2 at = h.Area == Area.Pool ? Vector2.Lerp(h.Tee, h.Basket, 0.64f) : h.Basket;
                    float SideClear(float side) { Vector2 q = at + Side(h) * (side * 22f); return Mathf.Abs(q.x - RiverX(q.y)); }
                    if (SideClear(-h.FeatureSide) > SideClear(h.FeatureSide) + 4f) h.FeatureSide = -h.FeatureSide;
                }
            // ...and the falls never lie over another hole's tee or basket.
            foreach (var h in Course.Holes)
                if (h.Area == Area.Falls) h.FeatureSide = FallsSide(h);
            Debug.Log("[DISX] Course: " + Course.Describe());
        }

        // ------------------------------------------------------------------ shaping the land

        /// <summary>0..1: how much a point is kept level and open for play (fairways, tees, paths).</summary>
        float FairwayWeight(float x, float z)
        {
            float fw = Course.FairwayHalfWidth, best = 0f;
            for (int i = 0; i < Course.Holes.Count; i++)
            {
                var h = Course.Holes[i];
                float d = CourseRecipe.DistanceToFairway(h, x, z, out float along);
                // Wider around the basket green, a little narrower off the tee.
                float half = fw * Mathf.Lerp(0.85f, 1.25f, along);
                float w = 1f - Mathf.InverseLerp(half - 2f, half + 16f, d);
                // Run on past the basket a little, so a long throw lands on level ground.
                Vector2 p = new Vector2(x, z);
                float past = Vector2.Distance(p, h.Basket + h.Direction * 10f);
                w = Mathf.Max(w, 1f - Mathf.InverseLerp(half, half + 14f, past));
                if (i + 1 < Course.Holes.Count)
                {
                    // The walk to the next tee.
                    var next = Course.Holes[i + 1];
                    float dp = DistanceToSegment(p, h.Basket, next.Tee);
                    w = Mathf.Max(w, (1f - Mathf.InverseLerp(3f, 12f, dp)) * 0.8f);
                }
                if (w > best) best = w;
            }
            return Mathf.Clamp01(best);
        }

        /// <summary>1 at the tees and baskets (kept dry: the river fills in there), 0 from 22 m away.</summary>
        float Pad(float x, float z)
        {
            if (!HasCourse) return Lane(x, z);
            Vector2 p = new Vector2(x, z);
            float best = 0f;
            foreach (var h in Course.Holes)
            {
                float d = Mathf.Min(Vector2.Distance(p, h.Tee), Vector2.Distance(p, h.Basket));
                best = Mathf.Max(best, 1f - Smooth(10f, 22f, d));
            }
            return best;
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            return Vector2.Distance(p, a + ab * t);
        }

        Vector2 PoolCentre(HoleRecipe h) => Vector2.Lerp(h.Tee, h.Basket, 0.64f);
        const float PoolRadius = 8.5f;
        // The pool hole's river: 14 m of turquoise water across the lane, fed by the fall.
        const float PoolRiverHalf = 7f, PoolRiverReach = 90f;
        float PoolRiverMeander(float u) => 5f * Mathf.Sin(u / 17f) + 2f * Mathf.Sin(u / 6.5f);
        void PoolRiverAt(HoleRecipe h, Vector2 p, out float u, out float w)
        {
            Vector2 c = PoolCentre(h);
            u = Vector2.Dot(p - c, Side(h));
            w = Vector2.Dot(p - c, h.Direction) - PoolRiverMeander(u);
        }
        /// <summary>The rock the fall pours from, on the far bank upstream of the lane.</summary>
        Vector2 PoolFallRock(HoleRecipe h)
        {
            float u = h.FeatureSide * 20f;
            return PoolCentre(h) + Side(h) * u + h.Direction * (PoolRiverMeander(u) + PoolRiverHalf + 7f);
        }
        Vector2 Side(HoleRecipe h) => new Vector2(h.Direction.y, -h.Direction.x);  // to the right of the line
        Vector2 FallsKnoll(HoleRecipe h) => h.Basket + Side(h) * (h.FeatureSide * 24f) + h.Direction * 8f;
        Vector2 FallsPool(HoleRecipe h) => h.Basket + Side(h) * (h.FeatureSide * 11f) + h.Direction * 3f;

        /// <summary>
        /// Which side of the green the falls, its pool and knoll go: the feature side, unless that
        /// puts the pool or the knoll near another hole's tee or basket (on seed 5 the pool lay over
        /// the next tee); then the other side, whichever is clearer.
        /// </summary>
        float FallsSide(HoleRecipe h)   // once, in PrepareCourse
        {
            float Clearance(float sgn)
            {
                Vector2 pool = h.Basket + Side(h) * (sgn * 11f) + h.Direction * 3f, knoll = h.Basket + Side(h) * (sgn * 24f) + h.Direction * 8f;
                float best = float.MaxValue;
                foreach (var o in Course.Holes)
                {
                    if (o == h) continue;
                    foreach (var q in new[] { o.Tee, o.Basket })
                        best = Mathf.Min(best, Mathf.Min(Vector2.Distance(q, pool) - 4f, Vector2.Distance(q, knoll) - 10f));
                }
                return best;
            }
            float s = h.FeatureSide != 0f ? Mathf.Sign(h.FeatureSide) : 1f;
            float a = Clearance(s);
            if (a > 14f) return s;
            Debug.Log($"[DISX] Falls on hole {h.Number}: {a:0} m clear on the feature side, {Clearance(-s):0} m on the other");
            return Clearance(-s) > a ? -s : s;
        }
        Vector2 CreekCentre(HoleRecipe h) => Vector2.Lerp(h.Tee, h.Basket, 0.5f);
        float CreekMeander(float u) => 4f * Mathf.Sin(u / 9f) + 1.5f * Mathf.Sin(u / 3.7f + 1f);

        /// <summary>0 on another hole's fairway, 1 well clear of it: one hole's rock never stands in the next one's lane.</summary>
        float OtherLanesClear(HoleRecipe own, float x, float z)
        {
            float clear = 1f, half = Course.FairwayHalfWidth;
            foreach (var o in Course.Holes)
            {
                if (o == own) continue;
                float d = CourseRecipe.DistanceToFairway(o, x, z, out _);
                clear = Mathf.Min(clear, Smooth(half + 2f, half + 20f, d));
            }
            return clear;
        }

        /// <summary>Carve and raise the land for each hole's area: pools, the creek, the falls knoll.</summary>
        float SculptCourse(float x, float z, float h)
        {
            Vector2 p = new Vector2(x, z);
            // Raised rock (the falls knoll, the pool's rock) never stands in the river.
            float riverClear = HasRiver ? Smooth(12f, 26f, Mathf.Abs(x - RiverX(z))) : 1f;
            foreach (var hole in Course.Holes)
            {
                switch (hole.Area)
                {
                    case Area.Pool:
                    {
                        PoolRiverAt(hole, p, out float ru, out float rw);
                        float reach = 1f - Smooth(PoolRiverReach - 12f, PoolRiverReach + 6f, Mathf.Abs(ru));
                        h = Mathf.Lerp(h, Mathf.Min(h, Mathf.Lerp(-2.6f, h, Smooth(PoolRiverHalf * 0.7f, PoolRiverHalf * 1.35f, Mathf.Abs(rw)))), reach);
                        // The rock the fall pours from, on the far bank.
                        Vector2 k = PoolFallRock(hole);
                        h += 4f * (1f - Smooth(4f, 12f, Vector2.Distance(p, k))) * riverClear * OtherLanesClear(hole, x, z);
                        // The tee stands on a rise above the river, so the whole crossing is in view.
                        h += 3.5f * (1f - Smooth(6f, 20f, Vector2.Distance(p, hole.Tee))) * OtherLanesClear(hole, x, z);
                        break;
                    }
                    case Area.Falls:
                    {
                        // A stepped granite knoll behind the green, three ledges high.
                        float dk = Vector2.Distance(p, FallsKnoll(hole));
                        float rise = 15f * (1f - Smooth(5f, 16f, dk)) * riverClear * OtherLanesClear(hole, x, z);
                        float step = rise / 5f;
                        rise = (Mathf.Floor(step) + Smooth(0.75f, 1f, step - Mathf.Floor(step))) * 5f;
                        h += rise;
                        float dp = Vector2.Distance(p, FallsPool(hole));
                        h = Mathf.Min(h, Mathf.Lerp(-2.0f, h, Smooth(3f, 6.5f, dp)));
                        break;
                    }
                    case Area.Stream:
                    {
                        Vector2 c = CreekCentre(hole), dir = hole.Direction, side = Side(hole);
                        float u = Vector2.Dot(p - c, side), w = Vector2.Dot(p - c, dir) - CreekMeander(u);
                        if (Mathf.Abs(u) < 80f)
                            h -= 1.7f * (1f - Smooth(2.2f, 4.8f, Mathf.Abs(w))) * (1f - Smooth(60f, 78f, Mathf.Abs(u)));
                        break;
                    }
                }
            }
            return h;
        }

        /// <summary>The nearest hole's area and how strongly a point belongs to it (0..1).</summary>
        HoleRecipe AreaAt(float x, float z, out float weight, out float distance)
        {
            var h = Course.Nearest(x, z, out distance, out _);
            weight = 1f - Smooth(20f, 75f, distance);
            return h;
        }

        Color AreaGround(Color c, float x, float z, float slope)
        {
            if (!HasCourse) return c;
            var hole = AreaAt(x, z, out float w, out float dist);
            if (hole == null || w <= 0.001f) return c;
            float v = Fbm(x * 0.05f + 3f, z * 0.05f, 2);
            // Areas flow into one another: every hole near enough adds its own ground, weighted by
            // how near it is, so meadow turns to red sand and sand to forest floor over tens of metres
            // instead of switching at the line halfway between two holes.
            Color sum = new Color(0f, 0f, 0f, 0f); float wsum = 0f;
            foreach (var other in Course.Holes)
            {
                float d = CourseRecipe.DistanceToFairway(other, x, z, out _);
                float wi = 1f - Smooth(0f, 40f, d - dist);
                if (wi <= 0.001f) continue;
                wi *= wi;
                sum += AreaTint(other, c, x, z, d, v) * wi; wsum += wi;
            }
            Color tint = wsum > 0f ? sum / wsum : c;
            c = Color.Lerp(c, tint, w * (1f - Smooth(0.25f, 0.45f, slope)));
            return AreaGroundRest(hole, c, tint, x, z, slope);
        }

        Color AreaTint(HoleRecipe hole, Color c, float x, float z, float dist, float v)
        {
            Color tint = c;
            switch (hole.Area)
            {
                case Area.RedRock:
                case Area.SlotCanyon:
                    tint = Color.Lerp(new Color(0.66f, 0.34f, 0.19f), new Color(0.78f, 0.48f, 0.28f), v); break;
                case Area.DesertRiver:
                    tint = Color.Lerp(new Color(0.74f, 0.62f, 0.42f), new Color(0.62f, 0.55f, 0.36f), v);
                    tint = Color.Lerp(tint, new Color(0.45f, 0.50f, 0.28f), Smooth(0.6f, 0.75f, Fbm(x * 0.06f, z * 0.06f, 2)) * 0.6f); break;
                case Area.Sequoia:
                    tint = Color.Lerp(new Color(0.30f, 0.27f, 0.15f), new Color(0.24f, 0.36f, 0.14f), v); break;
                case Area.Stream:
                    tint = Color.Lerp(new Color(0.16f, 0.38f, 0.12f), new Color(0.28f, 0.48f, 0.18f), v); break;
                case Area.Pool:
                case Area.Falls:
                    tint = Color.Lerp(new Color(0.18f, 0.46f, 0.16f), new Color(0.32f, 0.56f, 0.20f), v); break;
                case Area.Overlook:
                    tint = Color.Lerp(new Color(0.56f, 0.56f, 0.24f), new Color(0.44f, 0.50f, 0.20f), v); break;
                case Area.Meadow:
                {
                    // Wildflowers: drifts of gold and violet in the meadow grass, off the fairway.
                    float f = Smooth(0.62f, 0.72f, Fbm(x * 0.05f + 11f, z * 0.05f, 2)) * Smooth(10f, 22f, dist);
                    Color flower = Fbm(x * 0.03f, z * 0.03f + 40f, 2) > 0.5f ? new Color(0.86f, 0.74f, 0.22f) : new Color(0.56f, 0.42f, 0.70f);
                    tint = Color.Lerp(c, flower, f * 0.55f); break;
                }
            }
            return tint;
        }

        Color AreaGroundRest(HoleRecipe hole, Color c, Color tint, float x, float z, float slope)
        {
            // The rock the pool's fall pours from and the stepped falls knoll are granite with moss
            // on the ledges, not grassy hills.
            {
                Vector2 p2 = new Vector2(x, z);
                float rockW = 0f;
                if (hole.Area == Area.Pool)
                    rockW = 1f - Smooth(7f, 12f, Vector2.Distance(p2, PoolFallRock(hole)));
                else if (hole.Area == Area.Falls)
                    rockW = 1f - Smooth(12f, 17f, Vector2.Distance(p2, FallsKnoll(hole)));
                if (rockW > 0f)
                {
                    float mv = Fbm(x * 0.07f, z * 0.07f + 9f, 2);
                    Color stone = Color.Lerp(Recipe.Granite * 0.78f, Recipe.Granite * 1.02f, mv);
                    Color moss = Color.Lerp(new Color(0.20f, 0.34f, 0.12f), new Color(0.32f, 0.44f, 0.16f), mv);
                    Color rock = Color.Lerp(stone, moss, Smooth(0.25f, 0.1f, slope) * 0.75f * Smooth(0.45f, 0.6f, mv));
                    c = Color.Lerp(c, rock, rockW);
                }
            }
            // The fairway itself: shorter, lighter grass (or packed sand in the desert and canyons).
            float fairway = FairwayWeight(x, z);
            bool sandy = hole.Area == Area.RedRock || hole.Area == Area.SlotCanyon || hole.Area == Area.DesertRiver;
            Color mown = sandy ? Color.Lerp(tint, new Color(0.82f, 0.62f, 0.42f), 0.35f) : Color.Lerp(Recipe.GrassB, new Color(0.38f, 0.55f, 0.21f), 0.5f);
            c = Color.Lerp(c, mown, Smooth(0.55f, 0.9f, fairway) * 0.55f);
            // Worn ground round each tee pad: the grass trodden thin and the soil showing, patchy.
            foreach (var th in Course.Holes)
            {
                Vector2 rel = new Vector2(x, z) - (th.Tee - th.Direction * 0.6f);
                float al = Mathf.Abs(Vector2.Dot(rel, th.Direction)) - 2.1f, ac = Mathf.Abs(rel.x * th.Direction.y - rel.y * th.Direction.x) - 1.2f;
                float pd = new Vector2(Mathf.Max(al, 0f), Mathf.Max(ac, 0f)).magnitude;
                if (pd > 6f) continue;
                float worn = (1f - Smooth(0.6f, 3.5f + 2f * Fbm(x * 0.12f, z * 0.12f, 2), pd)) * (0.55f + 0.45f * Fbm(x * 0.15f + 5f, z * 0.15f, 2));
                Color soil = Color.Lerp(new Color(0.46f, 0.39f, 0.29f), tint, 0.25f);
                c = Color.Lerp(c, soil, worn * 0.7f);
            }
            return c;
        }

        /// <summary>Is this point (course space) in water: a pool, the creek or the river?</summary>
        /// <summary>Where a hole has its own water (the turquoise river, the falls pool), the valley river runs underground.</summary>
        bool RiverHiddenAt(float x, float z)
        {
            if (!HasCourse) return false;
            var nh = Course.Nearest(RiverX(z), z, out float nd, out _);
            return nh != null && (nh.Area == Area.Pool || nh.Area == Area.Falls) && nd < 45f;
        }

        public bool InWater(float x, float z)
        {
            Vector2 p = new Vector2(x, z);
            if (HasRiver && Mathf.Abs(x - RiverX(z)) < Recipe.RiverWidth * 0.8f && Pad(x, z) < 0.3f && !RiverHiddenAt(x, z)) return true;
            if (!HasCourse) return false;
            foreach (var h in Course.Holes)
            {
                if (h.Area == Area.Pool) { PoolRiverAt(h, p, out float ru, out float rw); if (Mathf.Abs(ru) < PoolRiverReach - 8f && Mathf.Abs(rw) < PoolRiverHalf * 0.95f) return true; }
                if (h.Area == Area.Falls && Vector2.Distance(p, FallsPool(h)) < 5.6f) return true;
                if (h.Area == Area.Stream)
                {
                    Vector2 c = CreekCentre(h);
                    float u = Vector2.Dot(p - c, Side(h)), w = Vector2.Dot(p - c, h.Direction) - CreekMeander(u);
                    if (Mathf.Abs(u) < 70f && Mathf.Abs(w) < 3.2f && HeightAt(x, z) < -0.6f) return true;
                }
            }
            return false;
        }

        public enum LieRule { Fine, Water, Unplayable }

        /// <summary>
        /// Where the next throw is played from, given where the disc came to rest and where the last
        /// throw was made (both course space). In water: one penalty stroke, from the last dry point
        /// on the way in (as in real disc golf). Up on a rock, a wall or in a tree, or wedged in the
        /// rock: free relief, back toward the fairway until there is room to throw. Otherwise the
        /// ground under the disc.
        /// </summary>
        public Vector3 PlayableLie(Vector3 rest, Vector3 from, int holeNumber, out LieRule rule)
        {
            rule = LieRule.Fine;
            Vector3 OnGround(Vector3 p) => new Vector3(p.x, HeightAt(p.x, p.z), p.z);
            // Resting on something you can stand on (the footbridge, a tee pad): play from there.
            if (Root != null && Physics.Raycast(Root.TransformPoint(rest + Vector3.up * 0.5f), Vector3.down, out var hit, 1.2f, ~0, QueryTriggerInteraction.Ignore)
                && (hit.collider.name == "Footbridge" || hit.collider.name.StartsWith("Tee Pad")))
                return Root.InverseTransformPoint(hit.point);
            float ground = HeightAt(rest.x, rest.z);
            if (InWater(rest.x, rest.z) && rest.y < ground + 1.2f)
            {
                rule = LieRule.Water;
                Vector3 d = rest - from; d.y = 0f;
                float len = d.magnitude;
                Vector3 p = rest;
                for (float s = 0f; s <= len; s += 0.5f)
                {
                    p = rest - d / Mathf.Max(len, 1e-3f) * s;
                    if (!InWater(p.x, p.z)) break;
                }
                p -= d / Mathf.Max(len, 1e-3f) * 1.5f;  // a step back onto the bank
                // Tim, 29 Dec: from the shore on the thrower's side (the side farther from the basket),
                // where the disc went in, as in real disc golf. Never a free drop across the water.
                return Clear(OnGround(p), holeNumber);
            }
            Vector3 g = OnGround(rest);
            // A throw that got nowhere (the disc dropped against a trunk or a rock right in front) means
            // there is no line from here: relief, as for a blocked stance.
            Vector3 moved = rest - from; moved.y = 0f;
            bool noLine = moved.magnitude < 1.0f || LineBlocked(g, holeNumber);
            if (rest.y > g.y + 1.5f || Blocked(g) || noLine)
            {
                rule = LieRule.Unplayable;
                return Clear(g, holeNumber, noLine);
            }
            return g;
        }

        /// <summary>Is there rock or a tree where a player would stand and throw at <paramref name="ground"/>?</summary>
        bool Blocked(Vector3 ground)
        {
            if (Root == null) return false;
            Vector3 w = Root.TransformPoint(ground + Vector3.up * 1.1f);
            foreach (var c in Physics.OverlapCapsule(w - Vector3.up * 0.6f, w + Vector3.up * 0.5f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c.attachedRigidbody != null) continue;            // discs
                if (!c.transform.IsChildOf(Root)) continue;           // the basket, the room, the player
                if (c.transform.parent != null && c.transform.parent.name == "Ground") continue;
                if (c.name == "Footbridge" || c.name.StartsWith("Tee Pad")) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Is there rock or a trunk right in front of a player standing at <paramref name="ground"/>,
        /// facing the basket (a throw would hit it within a couple of metres)? Then there is no line.
        /// </summary>
        bool LineBlocked(Vector3 ground, int holeNumber)
        {
            if (Root == null || Course == null) return false;
            var h = Course.Hole(holeNumber);
            if (h == null) return false;
            Vector3 toB = new Vector3(h.Basket.x - ground.x, 0f, h.Basket.y - ground.z);
            float lb = toB.magnitude;
            if (lb < 3f) return false;
            Vector3 eye = Root.TransformPoint(ground + Vector3.up * 1.25f);
            Vector3 dir = Root.TransformDirection(toB / lb);
            foreach (var hit in Physics.SphereCastAll(eye, 0.18f, dir, 2.2f, ~0, QueryTriggerInteraction.Ignore))
            {
                var c = hit.collider;
                if (c.attachedRigidbody != null) continue;
                if (!c.transform.IsChildOf(Root)) continue;
                if (c.transform.parent != null && c.transform.parent.name == "Ground") continue;
                if (c.name == "Footbridge" || c.name.StartsWith("Tee Pad")) continue;
                return true;
            }
            return false;
        }

        /// <summary>Move a lie toward the hole's fairway line until there is room to throw.</summary>
        Vector3 Clear(Vector3 lie, int holeNumber, bool noLine = false)
        {
            var h = Course != null ? Course.Hole(holeNumber) : null;
            if (h == null || (!noLine && !Blocked(lie))) return lie;
            if (noLine)
            {
                // No line from here: back along the hole, 3 m nearer the tee, onto the fairway line.
                CourseRecipe.DistanceToFairway(h, lie.x, lie.z, out float a0);
                float len = Mathf.Max(1f, Vector2.Distance(h.Tee, h.Basket));
                for (float t = a0 - 3f / len; t >= 0f; t -= 1f / len)
                {
                    Vector2 q = Vector2.Lerp(h.Tee, h.Basket, t);
                    var g = new Vector3(q.x, HeightAt(q.x, q.y), q.y);
                    if (!Blocked(g) && !InWater(q.x, q.y) && !LineBlocked(g, holeNumber)) return g;
                }
            }
            CourseRecipe.DistanceToFairway(h, lie.x, lie.z, out float along);
            Vector2 target = Vector2.Lerp(h.Tee, h.Basket, along);
            Vector2 p = new Vector2(lie.x, lie.z);
            float dist = Vector2.Distance(p, target);
            for (float s = 1f; s <= dist + 0.01f; s += 1f)
            {
                Vector2 q = Vector2.MoveTowards(p, target, s);
                var g = new Vector3(q.x, HeightAt(q.x, q.y), q.y);
                if (!Blocked(g) && !InWater(q.x, q.y) && !LineBlocked(g, holeNumber)) return g;
            }
            // Still blocked on the line itself: step back toward the tee.
            for (float t = along; t >= 0f; t -= 0.02f)
            {
                Vector2 q = Vector2.Lerp(h.Tee, h.Basket, t);
                var g = new Vector3(q.x, HeightAt(q.x, q.y), q.y);
                if (!Blocked(g) && !InWater(q.x, q.y) && !LineBlocked(g, holeNumber)) return g;
            }
            return new Vector3(h.Tee.x, HeightAt(h.Tee.x, h.Tee.y), h.Tee.y);
        }

        /// <summary>Pines grow here: off fairways and paths, and not in the desert, the red rock or the canyon.</summary>
        bool PinesAllowed(float x, float z)
        {
            if (!HasCourse) return true;
            if (FairwayWeight(x, z) > 0.02f) return false;
            var hole = AreaAt(x, z, out _, out float dist);
            if (hole == null) return true;
            switch (hole.Area)
            {
                case Area.RedRock: case Area.SlotCanyon: case Area.DesertRiver: return dist > 90f;
                case Area.Sequoia: return dist > 40f;
                case Area.Pool: case Area.Falls: return dist > 20f;
            }
            return dist > Course.FairwayHalfWidth + 8f;
        }

        // ------------------------------------------------------------------ dressing each area

        IEnumerator BuildCourseAreas()
        {
            if (!HasCourse) yield break;
            var parent = new GameObject("Course").transform;
            parent.SetParent(Root, false);
            if (Features != null) Features.BeginCourse();
            foreach (var hole in Course.Holes)
            {
                var area = new GameObject($"Hole {hole.Number} ({hole.Area})").transform;
                area.SetParent(parent, false);
                var rnd = new System.Random(Recipe.Seed * 101 + hole.Number);
                switch (hole.Area)
                {
                    case Area.RedRock: Hoodoos(area, hole, rnd); break;
                    case Area.Pool: Pool(area, hole, rnd); break;
                    case Area.Sequoia: Sequoias(area, hole, rnd); break;
                    case Area.Stream: Creek(area, hole, rnd); break;
                    case Area.SlotCanyon: SlotCanyon(area, hole, rnd); break;
                    case Area.DesertRiver: Saguaros(area, hole, rnd); break;
                    case Area.Falls: TieredFalls(area, hole, rnd); break;
                }
                TeePad(area, hole);
                if (Features != null) Features.BuildHole(area, hole, HeightAt, Recipe.Seed * 13 + hole.Number);
                yield return null;
            }
            BuildPaths(parent);
            yield return BuildDensity(parent);
            yield return BuildGrass(parent);
            BuildGrassField(parent);
        }

        Vector3 Ground(Vector2 p, float sink = 0f) => new Vector3(p.x, HeightAt(p.x, p.y) - sink, p.y);

        /// <summary>A spot beside the hole, <paramref name="minOff"/> to <paramref name="maxOff"/> m off the line, clear of every fairway.</summary>
        /// <summary>Under the slot canyon's rock (its walls, tops and domes): nothing grows or stands here.</summary>
        public bool UnderSlotRock(float x, float z)
        {
            if (!HasCourse) return false;
            Vector2 p = new Vector2(x, z);
            foreach (var h in Course.Holes)
            {
                if (h.Area != Area.SlotCanyon) continue;
                Vector2 d = h.Basket - h.Tee; float len = d.magnitude; if (len < 1f) continue; d /= len;
                float t = Vector2.Dot(p - h.Tee, d) / len;
                if (t < 0.08f || t > 0.97f) continue;
                float w = Mathf.Abs(Vector2.Dot(p - h.Tee, new Vector2(d.y, -d.x)));
                if (w > 2.6f && w < 36f) return true;
            }
            return false;
        }

        bool SpotBeside(HoleRecipe h, System.Random rnd, float minOff, float maxOff, out Vector2 spot, float alongMin = -0.1f, float alongMax = 1.15f)
        {
            for (int tries = 0; tries < 20; tries++)
            {
                float t = Mathf.Lerp(alongMin, alongMax, (float)rnd.NextDouble());
                float off = Mathf.Lerp(minOff, maxOff, (float)rnd.NextDouble()) * (rnd.NextDouble() < 0.5 ? -1f : 1f);
                spot = Vector2.Lerp(h.Tee, h.Basket, t) + Side(h) * off;
                if (FairwayWeight(spot.x, spot.y) < 0.05f && !UnderSlotRock(spot.x, spot.y)) return true;
            }
            spot = default;
            return false;
        }

        GameObject Place(string name, Transform parent, Mesh mesh, Vector3 at, float yaw, Vector3 scale, bool collide, Material mat = null)
        {
            var go = AddMesh(name, parent, mesh, mat != null ? mat : LandscapeMaterial, collide);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = scale;
            return go;
        }

        void Hoodoos(Transform parent, HoleRecipe h, System.Random rnd)
        {
            var meshes = new Mesh[4];
            for (int i = 0; i < meshes.Length; i++) meshes[i] = Own(Shapes.Hoodoo(Recipe.Seed * 7 + i + h.Number * 5, Recipe.Sandstone));
            int count = 14;
            for (int i = 0; i < count; i++)
            {
                if (!SpotBeside(h, rnd, 13f, 48f, out var s)) continue;
                float k = 0.8f + (float)rnd.NextDouble() * 0.9f;
                Place("Hoodoo", parent, meshes[i % meshes.Length], Ground(s, 0.6f), (float)rnd.NextDouble() * 360f, new Vector3(k, k * (0.8f + 0.5f * (float)rnd.NextDouble()), k), true);
            }
        }

        void Pool(Transform parent, HoleRecipe h, System.Random rnd)
        {
            Vector2 c = PoolCentre(h), dir = h.Direction, side = Side(h);
            // A wide turquoise river across the lane: a ribbon of water that winds in from the fall
            // and on out of sight. A disc in it is lost (a stroke, and play from the bank).
            Water(parent, "River Mouth", c, 0.5f, -3f, true);   // makes the turquoise material
            var verts = new List<Vector3>(); var cols = new List<Color>(); var norms = new List<Vector3>(); var tris = new List<int>();
            float[] across = { -1.12f, -0.75f, 0f, 0.75f, 1.12f };
            int row = 0;
            for (float u = -PoolRiverReach; u <= PoolRiverReach; u += 3f, row++)
            {
                Vector2 mid = c + side * u + dir * PoolRiverMeander(u);
                foreach (float a in across)
                {
                    Vector2 q = mid + dir * (a * PoolRiverHalf);
                    verts.Add(new Vector3(q.x, -0.55f, q.y)); norms.Add(Vector3.up);
                    float depth = Mathf.Min(1f - Mathf.Abs(a) / 1.12f, ShoreDepth(q.x, q.y, -0.55f)) * (Mathf.Abs(a) > 1.1f ? 0f : 1f);   // from the ground: shallows follow the bank
                    cols.Add(new Color(depth, depth, depth, 1f));
                }
                if (row > 0)
                {
                    int b = (row - 1) * across.Length, k2 = row * across.Length;
                    for (int j = 0; j < across.Length - 1; j++) tris.AddRange(new[] { b + j, b + j + 1, k2 + j, b + j + 1, k2 + j + 1, k2 + j });
                }
            }
            var river = Own(new Mesh { name = "Turquoise River" });
            river.SetVertices(verts); river.SetNormals(norms); river.SetColors(cols); river.SetTriangles(tris, 0); river.RecalculateBounds();
            AddReflection(AddMesh("Turquoise River", parent, river, _poolMaterial != null ? _poolMaterial : WaterMaterial, false, false), new Vector3(c.x, -0.55f, c.y), 70f);
            // The fall: off the rock on the far bank, a sheet down its face into the river.
            Vector2 k = PoolFallRock(h);
            Vector2 riverAtK = c + side * Vector2.Dot(k - c, side) + dir * PoolRiverMeander(Vector2.Dot(k - c, side));
            var lip = Vector2.MoveTowards(k, riverAtK, 4.5f);
            var from = Ground(lip) + Vector3.up * 5.5f;
            var to = new Vector3(Vector2.Lerp(lip, riverAtK, 0.6f).x, -0.5f, Vector2.Lerp(lip, riverAtK, 0.6f).y);
            LocalFall(parent, from, to, 4.2f, h.Number);
            var block = Recipe.Granite * 0.86f + new Color(0.01f, 0.04f, 0.01f);
            Place("Fall Rock", parent, Own(Shapes.Boulder(rnd.Next(), block, 4)), Ground(k, 0.6f), (float)rnd.NextDouble() * 360f, new Vector3(13f, 15f, 11f), true);
            // Mossy boulders along both banks, off the lane.
            var mossy = Recipe.Granite * 0.75f + new Color(0.02f, 0.10f, 0.02f);
            for (int i = 0; i < 22; i++)
            {
                float u = Mathf.Lerp(-PoolRiverReach + 10f, PoolRiverReach - 10f, (float)rnd.NextDouble());
                if (Mathf.Abs(u) < Course.FairwayHalfWidth + 3f) continue;
                float bank = (rnd.NextDouble() < 0.5 ? -1f : 1f) * PoolRiverHalf * (1.0f + 0.25f * (float)rnd.NextDouble());
                Vector2 s = c + side * u + dir * (PoolRiverMeander(u) + bank);
                float sz = 0.9f + (float)rnd.NextDouble() * 1.8f;
                Place("River Rock", parent, Own(Shapes.Boulder(rnd.Next(), mossy)), Ground(s, sz * 0.25f), (float)rnd.NextDouble() * 360f, new Vector3(sz * 1.4f, sz, sz * 1.2f), true);
            }
        }

        void Sequoias(Transform parent, HoleRecipe h, System.Random rnd)
        {
            var meshes = new Mesh[3]; var radii = new float[3];
            for (int i = 0; i < meshes.Length; i++) meshes[i] = Own(Shapes.Sequoia(Recipe.Seed * 3 + i + h.Number, out radii[i]));
            for (int i = 0; i < 16; i++)
            {
                if (!SpotBeside(h, rnd, 16f, 48f, out var s)) continue;
                int m = i % meshes.Length;
                // Stand on the lowest ground under the flared base, so no part of it hangs in the air;
                // skip steep spots where the base would bury itself on one side.
                float lo = float.MaxValue, hi = float.MinValue;
                for (int k = 0; k < 8; k++)
                {
                    float ang = k * Mathf.PI / 4f; Vector2 q = s + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radii[m] * 1.4f;
                    float hq = HeightAt(q.x, q.y); lo = Mathf.Min(lo, hq); hi = Mathf.Max(hi, hq);
                }
                if (hi - lo > 3.5f) continue;
                Vector3 foot = Ground(s); foot.y = Mathf.Min(foot.y, lo) - 0.4f;
                var go = Place("Giant Sequoia", parent, meshes[m], foot, (float)rnd.NextDouble() * 360f, Vector3.one, false);
                var cap = go.AddComponent<CapsuleCollider>();
                cap.radius = radii[m] * 0.9f; cap.height = 80f; cap.center = new Vector3(0f, 40f, 0f);
                if (i % 4 == 0) TreeSpots.Add(go.transform.localPosition + Vector3.up * 55f);
            }
            SunShafts(parent, h, 6, 8f, 36f, 52f);
        }

        void Creek(Transform parent, HoleRecipe h, System.Random rnd)
        {
            Vector2 c = CreekCentre(h), dir = h.Direction, side = Side(h);
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tris = new List<int>();
            int k = 0;
            for (float u = -70f; u <= 70f; u += 3f, k++)
            {
                Vector2 mid = c + side * u + dir * CreekMeander(u);
                Vector2 across = dir * 3.4f;
                float y = -0.95f;
                verts.Add(new Vector3(mid.x - across.x, y, mid.y - across.y)); verts.Add(new Vector3(mid.x + across.x, y, mid.y + across.y));
                norms.Add(Vector3.up); norms.Add(Vector3.up);
                if (k > 0) { int a = k * 2; tris.AddRange(new[] { a - 2, a - 1, a, a - 1, a + 1, a }); }
            }
            var mesh = Own(new Mesh { name = "Creek" });
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            AddMesh("Creek", parent, mesh, WaterMaterial, false, false);
            // The footbridge where the fairway crosses.
            Vector2 at = c + dir * CreekMeander(0f);
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            Place("Footbridge", parent, Own(Shapes.Bridge(11f, 1.9f)), new Vector3(at.x, 0.05f, at.y), yaw, Vector3.one, true, OverlayMaterial);
            WaterfallSpots.Add(new Vector3(at.x, 0f, at.y));
            // Mossy boulders along the banks.
            var mossy = Recipe.Granite * 0.7f + new Color(0.02f, 0.12f, 0.03f);
            for (int i = 0; i < 14; i++)
            {
                float u = Mathf.Lerp(-60f, 60f, (float)rnd.NextDouble());
                if (Mathf.Abs(u) < 6f) continue;
                Vector2 s = c + side * u + dir * (CreekMeander(u) + (rnd.NextDouble() < 0.5 ? -1f : 1f) * (3.5f + 2f * (float)rnd.NextDouble()));
                float sz = 0.8f + (float)rnd.NextDouble() * 1.8f;
                Place("Creek Rock", parent, Own(Shapes.Boulder(rnd.Next(), mossy)), Ground(s, sz * 0.25f), (float)rnd.NextDouble() * 360f, new Vector3(sz * 1.3f, sz, sz), true);
            }
        }

        /// <summary>
        /// Swirled slickrock: cross-bedded sandstone whose bands curve and fold across the rock, as in
        /// the Arizona photos. Colour only, from the point's own position, so it matches wherever used.
        /// </summary>
        Color Slickrock(float x, float y, float z, float shade)
        {
            // Bands a metre or two apart on the faces (from height) and on the tops (from a warped
            // pattern across the rock), so swirls show from beside the slot and from above it.
            float w = Fbm(x * 0.05f + 7f, z * 0.05f, 3) * 7f;
            float s = y * 1.4f + Mathf.Sin(x * 0.45f + w) * 2.2f + Mathf.Sin(z * 0.38f - w * 0.8f) * 2.0f + w * 1.6f;
            float band = Mathf.Sin(s) * 0.5f + 0.5f;
            float fine = Mathf.Sin(s * 4.3f + w) * 0.5f + 0.5f;
            Color col = Color.Lerp(Recipe.Sandstone * 0.74f, Recipe.Sandstone * 1.18f + new Color(0.10f, 0.08f, 0.05f), band);
            col = Color.Lerp(col, new Color(0.90f, 0.70f, 0.52f), Smooth(0.8f, 1f, band) * 0.65f);
            col *= 0.92f + 0.08f * fine;
            col.a = shade;
            return col;
        }

        void SlotCanyon(Transform parent, HoleRecipe h, System.Random rnd)
        {
            float phase = (float)rnd.NextDouble() * 6f;
            foreach (float sgn in new[] { -1f, 1f })
            {
                // Each wall is solid rock: the inner face of the slot, a rounded rim, a slickrock top
                // running back from the edge, an outer face down to the ground and closed ends, so no
                // thin sheet or open edge can ever show from any side.
                const int cols = 64, rows = 30, tops = 7, outs = 6;
                int stride = rows + 1 + tops + outs;
                var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
                float t0 = 0.1f, t1 = 0.95f;
                for (int i = 0; i <= cols; i++)
                {
                    float f = i / (float)cols, along = Mathf.Lerp(t0, t1, f);
                    Vector2 mid = Vector2.Lerp(h.Tee, h.Basket, along);
                    // The tee end is a cliff face with the slot cut into it, as a real slot's mouth; at the
                    // far end the walls sink into the ground as long slickrock ramps, falling away from the
                    // player. (A flared or ramped end seen from the tee showed as a thin standing sliver.)
                    float ends = Smooth(0.75f, 1f, f);
                    // The gap narrows and widens, flaring open at both ends.
                    float gap = 5.2f + 2.2f * Mathf.Sin(f * Mathf.PI * 2.6f + phase + sgn) + 2.5f * ends;
                    // The walls fall away at both ends into low rounded slickrock, not a cut edge.
                    float top = Mathf.Lerp(15f + 7f * Fbm(f * 3f + sgn * 5f, phase, 2), 0.3f, ends * ends * (3f - 2f * ends));
                    float back = 9f + 5f * Fbm(f * 2f + sgn * 9f, phase + 3f, 2);
                    for (int j = 0; j < stride; j++)
                    {
                        float y, off; bool face = false;
                        if (j <= rows)
                        {
                            float g = j / (float)rows; face = true;
                            y = Mathf.Lerp(-1f, top, g);
                            off = gap + Mathf.Sin(g * Mathf.PI) * -0.8f + 1.1f * (Fbm(f * 9f + sgn * 3f, g * 3f + phase, 2) - 0.5f) * 2f + g * 1.5f;
                        }
                        else if (j <= rows + tops)
                        {
                            // The rim rounds over, then the top slopes gently away, rolling a little.
                            float k = (j - rows) / (float)tops;
                            float rim = gap + 1.5f + 1.1f * (Fbm(f * 9f + sgn * 3f, 3f + phase, 2) - 0.5f) * 2f;
                            off = rim + k * k * back + 0.6f * k;
                            y = top + 0.4f * Mathf.Sin(k * Mathf.PI) - 1.2f * k * k + 1.2f * (Fbm(f * 6f + sgn, k * 2f + phase, 2) - 0.5f) * k;
                        }
                        else
                        {
                            float k = (j - rows - tops) / (float)outs;
                            // Outside, the rock rolls away as a broad slickrock dome to the desert floor:
                            // from above the slot is a crack in a plain of stone, not a pair of thin walls.
                            off = gap + 1.5f + back + 0.6f + k * (6f + top * 0.5f);
                            y = Mathf.Lerp(top - 1.2f, -1.2f, k * k);
                        }
                        Vector2 p = mid + Side(h) * (sgn * off);
                        v.Add(new Vector3(p.x, y, p.y));
                        float lit = face ? Mathf.Lerp(0.35f, 1f, Mathf.Clamp01((y + 1f) / (top + 1f))) : 1f;
                        c.Add(Slickrock(p.x, y, p.y, lit));
                    }
                }
                for (int i = 0; i < cols; i++)
                    for (int j = 0; j < stride - 1; j++)
                    {
                        int a = i * stride + j, b = a + 1, d = a + stride, e = d + 1;
                        if (sgn < 0f) { t.Add(a); t.Add(b); t.Add(d); t.Add(b); t.Add(e); t.Add(d); }
                        else { t.Add(a); t.Add(d); t.Add(b); t.Add(b); t.Add(d); t.Add(e); }
                    }
                // End caps: the cross-section closed with its own vertices (a sharp edge, not smoothed).
                foreach (int i in new[] { 0, cols })
                {
                    int baseV = v.Count;
                    Vector3 cen = Vector3.zero;
                    for (int j = 0; j < stride; j++) cen += v[i * stride + j];
                    cen /= stride;
                    v.Add(cen); c.Add(Slickrock(cen.x, cen.y, cen.z, 0.8f));
                    for (int j = 0; j < stride; j++) { v.Add(v[i * stride + j]); var cc = c[i * stride + j]; cc.a = 0.8f; c.Add(cc); }
                    bool flip = (i == 0) ^ (sgn < 0f);
                    for (int j = 0; j < stride; j++)
                    {
                        int a = baseV + 1 + j, b = baseV + 1 + (j + 1) % stride;
                        if (flip) { t.Add(baseV); t.Add(a); t.Add(b); } else { t.Add(baseV); t.Add(b); t.Add(a); }
                    }
                }
                var mesh = Own(new Mesh { name = "Canyon Wall" });
                mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                AddMesh("Canyon Wall", parent, mesh, LandscapeMaterial, true);
            }
            // Shafts of sunlight slanting down into the slot.
            if (LightShaftMaterial != null)
                for (int i = 0; i < 4; i++)
                {
                    float along = Mathf.Lerp(0.25f, 0.7f, (i + (float)rnd.NextDouble() * 0.6f) / 4f);
                    Vector2 m = Vector2.Lerp(h.Tee, h.Basket, along);
                    var q = Own(ShaftQuad(2.2f + (float)rnd.NextDouble() * 1.5f, 20f));
                    var go = AddMesh("Light Shaft", parent, q, LightShaftMaterial, false, false);
                    go.transform.localPosition = new Vector3(m.x, HeightAt(m.x, m.y) - 0.5f, m.y);
                    // Slanting toward the sun, the way the light really falls into the slot.
                    go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, ToSunCourse);
                    go.GetComponent<MeshRenderer>().enabled = Recipe.SunRays > 0.05f;
                }
        }

        /// <summary>
        /// Shafts of sunlight slanting down between tall things (redwoods, rock), toward the sun. Only
        /// where the ground is in sun; their number follows the recipe's SunRays. Own random numbers,
        /// so adding them changes nothing else in the world.
        /// </summary>
        void SunShafts(Transform parent, HoleRecipe h, int most, float near, float far, float length)
        {
            if (LightShaftMaterial == null || Recipe.SunRays < 0.05f) return;
            var rs = new System.Random(Recipe.Seed * 977 + h.Number * 31);
            int n = Mathf.RoundToInt(most * Recipe.SunRays);
            for (int i = 0, tries = 0; i < n && tries < n * 6; tries++)
            {
                if (!SpotBeside(h, rs, near, far, out var s)) continue;
                Vector3 foot = new Vector3(s.x, HeightAt(s.x, s.y) - 0.3f, s.y);
                if (SunThroughLand(foot + Vector3.up, ToSunCourse, 0f) < 0.5f) continue;
                var q = Own(ShaftQuad(2.6f + (float)rs.NextDouble() * 2.4f, length * (0.8f + (float)rs.NextDouble() * 0.4f)));
                var go = AddMesh("Light Shaft", parent, q, LightShaftMaterial, false, false);
                go.transform.localPosition = foot;
                go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, ToSunCourse);
                i++;
            }
        }

        static Mesh ShaftQuad(float width, float height)
        {
            var m = new Mesh { name = "Light Shaft" };
            m.vertices = new[] { new Vector3(-width * 0.5f, 0f, 0f), new Vector3(width * 0.5f, 0f, 0f), new Vector3(width * 0.8f, height, 0f), new Vector3(-width * 0.8f, height, 0f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        void Saguaros(Transform parent, HoleRecipe h, System.Random rnd)
        {
            var meshes = new Mesh[5];
            for (int i = 0; i < meshes.Length; i++) meshes[i] = Own(Shapes.Saguaro(Recipe.Seed * 11 + i + h.Number));
            var combine = new List<CombineInstance>();
            for (int i = 0; i < 26; i++)
            {
                if (!SpotBeside(h, rnd, 6f, 50f, out var s)) continue;
                float k = 0.8f + (float)rnd.NextDouble() * 0.6f;
                var go = Place("Saguaro", parent, meshes[i % meshes.Length], Ground(s, 0.2f), (float)rnd.NextDouble() * 360f, Vector3.one * k, false);
                var cap = go.AddComponent<CapsuleCollider>();
                cap.radius = 0.4f; cap.height = 8f; cap.center = new Vector3(0f, 4f, 0f);
            }
            // Low desert boulders.
            var tan = Color.Lerp(Recipe.Sandstone, Recipe.Granite, 0.5f);
            for (int i = 0; i < 8; i++)
            {
                if (!SpotBeside(h, rnd, 8f, 40f, out var s)) continue;
                float sz = 0.8f + (float)rnd.NextDouble() * 1.8f;
                Place("Desert Rock", parent, Own(Shapes.Boulder(rnd.Next(), tan)), Ground(s, sz * 0.2f), (float)rnd.NextDouble() * 360f, new Vector3(sz * 1.5f, sz * 0.8f, sz), true);
            }
        }

        void TieredFalls(Transform parent, HoleRecipe h, System.Random rnd)
        {
            Vector2 knoll = FallsKnoll(h), pool = FallsPool(h);
            AddReflection(Water(parent, "Falls Pool", pool, 6.2f, -0.6f, true), new Vector3(pool.x, -0.6f, pool.y), 30f);
            // Three short drops, ledge to ledge, down the front of the knoll.
            Vector2 dirToPool = (pool - knoll).normalized;
            Vector3 prev = Ground(knoll + dirToPool * 2f) + Vector3.up * 0.3f;
            for (int tier = 0; tier < 3; tier++)
            {
                Vector2 next2 = Vector2.Lerp(knoll + dirToPool * 2f, pool, (tier + 1) / 3f);
                Vector3 next = tier == 2 ? new Vector3(pool.x, -0.55f, pool.y) : Ground(next2) + Vector3.up * 0.3f;
                LocalFall(parent, prev, next, 4.5f - tier * 0.6f, h.Number * 10 + tier, tier == 2);
                prev = next;
            }
            var mossy = Recipe.Granite * 0.8f + new Color(0.01f, 0.08f, 0.02f);
            // Big blocks framing the falls on the knoll.
            Vector2 across = new Vector2(dirToPool.y, -dirToPool.x);
            for (int i = -1; i <= 1; i += 2)
            {
                Vector2 s = knoll + across * (i * 7.5f) + dirToPool * 1.5f;
                float sz = 6f + (float)rnd.NextDouble() * 3f;
                Place("Falls Block", parent, Own(Shapes.Boulder(rnd.Next(), Recipe.Granite * 0.84f)), Ground(s, sz * 0.25f), (float)rnd.NextDouble() * 360f, new Vector3(sz * 1.3f, sz, sz * 1.1f), true);
            }
            for (int i = 0; i < 10; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                Vector2 s = knoll + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (6f + 8f * (float)rnd.NextDouble());
                float sz = 1.5f + (float)rnd.NextDouble() * 2.5f;
                Place("Falls Rock", parent, Own(Shapes.Boulder(rnd.Next(), mossy)), Ground(s, sz * 0.25f), (float)rnd.NextDouble() * 360f, new Vector3(sz * 1.3f, sz, sz), true);
            }
        }

        GameObject Water(Transform parent, string name, Vector2 centre, float radius, float y, bool turquoise)
        {
            if (turquoise && _poolMaterial == null && WaterMaterial != null)
            {
                _poolMaterial = new Material(WaterMaterial) { name = "Turquoise Water" };
                if (_poolMaterial.HasProperty("_Deep")) _poolMaterial.SetColor("_Deep", new Color(0.01f, 0.24f, 0.28f));
                if (_poolMaterial.HasProperty("_SkyColor")) _poolMaterial.SetColor("_SkyColor", new Color(0.40f, 0.66f, 0.70f));
                if (_poolMaterial.HasProperty("_Flow")) _poolMaterial.SetVector("_Flow", new Vector4(0.05f, 0.08f, 0f, 0f));
                if (_poolMaterial.HasProperty("_Shore")) _poolMaterial.SetFloat("_Shore", 1f);
                if (_poolMaterial.HasProperty("_ShallowColor")) _poolMaterial.SetColor("_ShallowColor", new Color(0.30f, 0.50f, 0.40f));
            }
            // Rings out from the middle, reaching a little past the rim: the ground hides what lies
            // under the bank, so the shore line is where the ground meets the water, and the depth
            // (colour r, for the shallows and foam) is read from the ground itself.
            const int seg = 36, rings = 6;
            var v = new List<Vector3> { new Vector3(centre.x, y, centre.y) };
            var cols = new List<Color> { Color.white * ShoreDepth(centre.x, centre.y, y) };
            var t = new List<int>();
            for (int k = 1; k <= rings; k++)
                for (int s = 0; s < seg; s++)
                {
                    float a = s / (float)seg * Mathf.PI * 2f;
                    float r = radius * 1.3f * k / rings * (0.9f + 0.15f * Mathf.PerlinNoise(Mathf.Cos(a) * 2f + centre.x, Mathf.Sin(a) * 2f));
                    float x = centre.x + Mathf.Cos(a) * r, z = centre.y + Mathf.Sin(a) * r;
                    v.Add(new Vector3(x, y, z));
                    float d = ShoreDepth(x, z, y) * (k == rings ? 0f : 1f);
                    cols.Add(new Color(d, d, d, 1f));
                    int i = 1 + (k - 1) * seg + s, j = 1 + (k - 1) * seg + (s + 1) % seg;
                    if (k == 1) { t.Add(0); t.Add(j); t.Add(i); }
                    else { int pi = i - seg, pj = j - seg; t.Add(pi); t.Add(pj); t.Add(i); t.Add(pj); t.Add(j); t.Add(i); }
                }
            var mesh = Own(new Mesh { name = name });
            mesh.SetVertices(v); mesh.SetColors(cols); mesh.SetTriangles(t, 0);
            var n = new Vector3[v.Count]; for (int i = 0; i < n.Length; i++) n[i] = Vector3.up; mesh.normals = n;
            mesh.RecalculateBounds();
            return AddMesh(name, parent, mesh, turquoise && _poolMaterial != null ? _poolMaterial : WaterMaterial, false, false);
        }

        /// <summary>A small fall from <paramref name="from"/> to <paramref name="to"/>, arcing out, with mist at the foot.</summary>
        void LocalFall(Transform parent, Vector3 from, Vector3 to, float width, int index, bool rainbow = true)
        {
            Vector3 flat = to - from; flat.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, flat.normalized);
            Vector3 across = side * width * 0.5f;
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            var fr = new System.Random(Recipe.Seed * 7919 + index * 131);
            float FR() => (float)fr.NextDouble();
            // The water breaks over rock: rocks stand in the lip and split it into strands of
            // different widths, each finding its own way down, bulging over a ledge part way.
            int strands = 3 + fr.Next(2);
            var edges = new List<float> { -1f };
            for (int k = 1; k < strands; k++) edges.Add(-1f + 2f * (k + (FR() - 0.5f) * 0.5f) / strands);
            edges.Add(1f);
            var mossyRock = Recipe.Granite * 0.72f + new Color(0.01f, 0.07f, 0.02f);
            const int steps = 14;
            for (int k = 0; k < strands; k++)
            {
                float gapL = k == 0 ? 0f : 0.10f + 0.12f * FR(), gapR = k == strands - 1 ? 0f : 0.10f + 0.12f * FR();
                float a0 = edges[k] + gapL, a1 = edges[k + 1] - gapR;
                if (a1 - a0 < 0.08f) continue;
                float lag = FR() * 0.12f, ledge = 0.35f + 0.3f * FR(), bulge = 0.25f + 0.35f * FR(), drift = (FR() - 0.5f) * 0.25f;
                int b0 = verts.Count; float v = FR() * 3f; Vector3 last = from;
                for (int s = 0; s <= steps; s++)
                {
                    float f = s / (float)steps;
                    // Water leaves the lip moving outward, then falls: a parabola, kicked out where it
                    // strikes a ledge on the way down.
                    float ff = Mathf.Clamp01(f * (1f + lag) - lag * 0.5f);
                    Vector3 p = from + flat * Mathf.Sqrt(ff) + Vector3.up * ((to.y - from.y) * ff * ff);
                    p += flat.normalized * bulge * Mathf.Exp(-Mathf.Pow((f - ledge) / 0.12f, 2f));
                    p += side * drift * width * f;
                    if (s > 0) v += Vector3.Distance(p, last);
                    last = p;
                    float wv = Mathf.Lerp(0.8f, 1.25f, f);
                    verts.Add(p + across * (a1 * wv)); uvs.Add(new Vector2(0f, v / 12f));
                    verts.Add(p + across * (a0 * wv)); uvs.Add(new Vector2(1f, v / 12f));
                    if (s > 0) { int a = b0 + s * 2; tris.AddRange(new[] { a - 2, a, a - 1, a - 1, a, a + 1 }); }
                }
                // The rock that splits this strand from the next.
                if (k < strands - 1)
                {
                    float mid = (a1 + edges[k + 1] + gapR) * 0.5f, rs = 0.7f + 0.6f * FR();
                    Vector3 at = from + across * mid + flat.normalized * 0.2f - Vector3.up * rs * 0.3f;
                    Place("Fall Rock", parent, Own(Shapes.Boulder(fr.Next(), mossyRock)), at, FR() * 360f, new Vector3(rs * 1.2f, rs, rs * 1.1f), true);
                }
            }
            // The ledge the water pours from, so it never starts in mid-air: a broad block whose
            // top is level with the lip, running back into the rock behind.
            {
                float lw = width * 1.25f, lh = Mathf.Max(1.6f, Mathf.Min(4f, (from.y - to.y) * 0.5f));
                Vector3 at = from - flat.normalized * (lw * 0.3f) - Vector3.up * (lh * 0.32f);
                Place("Fall Ledge", parent, Own(Shapes.Boulder(fr.Next(), mossyRock)), at, Quaternion.LookRotation(flat.normalized).eulerAngles.y, new Vector3(lw, lh, lw * 0.8f), true);
            }
            // White water breaking on rocks at the foot.
            for (int k = 0; k < 3; k++)
            {
                float rs = 0.6f + 0.7f * FR();
                Vector3 at = to + across * ((FR() - 0.5f) * 1.6f) - flat.normalized * (0.4f + FR()) - Vector3.up * rs * 0.25f;
                Place("Fall Rock", parent, Own(Shapes.Boulder(fr.Next(), mossyRock)), at, FR() * 360f, new Vector3(rs * 1.3f, rs * 0.8f, rs), true);
            }
            var mesh = Own(new Mesh { name = "Fall " + index });
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AddMesh("Fall " + index, parent, mesh, WaterfallMaterial, false, false);
            WaterfallSpots.Add(to);
            if (MistMaterial != null)
            {
                var mistGo = new GameObject("Spray " + index);
                mistGo.transform.SetParent(parent, false);
                mistGo.transform.localPosition = to + Vector3.up * 0.5f;
                var ps = mistGo.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true; main.startLifetime = 4f; main.startSpeed = 0.8f; main.startSize = new ParticleSystem.MinMaxCurve(2.5f, 5f);
                main.startColor = new Color(1f, 1f, 1f, 0.14f); main.maxParticles = 30; main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.gravityModifier = -0.03f; main.playOnAwake = true; main.prewarm = true;
                var em = ps.emission; em.rateOverTime = 6f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = width * 0.5f;
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                mistGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = MistMaterial;
                ps.Play();
            }
            if (rainbow && RainbowMaterial != null)
            {
                const int seg = 24;
                var rv = new List<Vector3>(); var ruv = new List<Vector2>(); var rt = new List<int>();
                float R = 11f, band = 9f;   // a broad veil of mist: the shader puts the bow where the sun allows
                for (int s = 0; s <= seg; s++)
                {
                    float a = Mathf.Lerp(0.2f, Mathf.PI - 0.2f, s / (float)seg);
                    Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    rv.Add(dir * R); ruv.Add(new Vector2(s / (float)seg, 0f));
                    rv.Add(dir * (R - band)); ruv.Add(new Vector2(s / (float)seg, 1f));
                    if (s > 0) { int k = s * 2; rt.AddRange(new[] { k - 2, k - 1, k, k - 1, k + 1, k }); }
                }
                var rm = Own(new Mesh { name = "Spray Rainbow " + index });
                rm.SetVertices(rv); rm.SetUVs(0, ruv); rm.SetTriangles(rt, 0); rm.RecalculateBounds();
                var bow = AddMesh("Spray Rainbow", parent, rm, RainbowMaterial, false, false);
                bow.transform.localPosition = to + Vector3.down * 2.5f;
                bow.transform.localRotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
            }
        }

        void TeePad(Transform parent, HoleRecipe h)
        {
            // A low stone pad at every tee, so the next hole is easy to find: plain grey concrete
            // with a bit of grain (Tim), set into the ground, its edges bevelled and chipped, with
            // soil and grass worked into the rim and a lighter worn patch where players stand.
            var go = new GameObject($"Tee Pad {h.Number}");
            go.transform.SetParent(parent, false);
            Vector2 c = h.Tee - h.Direction * 0.6f;
            // Sit on the highest corner, so the ground never shows through the pad.
            Vector2 sd = new Vector2(h.Direction.y, -h.Direction.x);
            float top = HeightAt(c.x, c.y);
            foreach (var q in new[] { c + h.Direction * 1.8f + sd * 0.9f, c + h.Direction * 1.8f - sd * 0.9f, c - h.Direction * 1.8f + sd * 0.9f, c - h.Direction * 1.8f - sd * 0.9f })
                top = Mathf.Max(top, HeightAt(q.x, q.y));
            go.transform.localPosition = new Vector3(c.x, top - 0.06f, c.y);
            go.transform.localRotation = Quaternion.Euler(0f, Mathf.Atan2(h.Direction.x, h.Direction.y) * Mathf.Rad2Deg, 0f);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(1.8f, 0.2f, 3.6f);

            var rs = new System.Random(Recipe.Seed * 131 + h.Number * 17);
            const int nx = 10, nz = 20;
            const float hx = 0.9f, hz = 1.8f;
            var v = new List<Vector3>(); var col = new List<Color>(); var t = new List<int>();
            Color grey = new Color(0.46f, 0.45f, 0.43f, 0.9f), dirt = new Color(0.36f, 0.31f, 0.24f, 0.9f), worn = new Color(0.50f, 0.50f, 0.49f, 0.9f);
            // A few chips knocked out of the edge, and where soil has crept on.
            var chips = new List<Vector3>();
            for (int k = 0; k < 5; k++)
            {
                float a = (float)rs.NextDouble() * 4f;
                Vector2 e = a < 1f ? new Vector2(Mathf.Lerp(-hx, hx, a), -hz) : a < 2f ? new Vector2(hx, Mathf.Lerp(-hz, hz, a - 1f)) : a < 3f ? new Vector2(Mathf.Lerp(hx, -hx, a - 2f), hz) : new Vector2(-hx, Mathf.Lerp(hz, -hz, a - 3f));
                chips.Add(new Vector3(e.x, e.y, 0.06f + (float)rs.NextDouble() * 0.12f));
            }
            for (int j = 0; j <= nz; j++)
                for (int i = 0; i <= nx; i++)
                {
                    float x = Mathf.Lerp(-hx, hx, i / (float)nx), z = Mathf.Lerp(-hz, hz, j / (float)nz);
                    float edge = Mathf.Min(hx - Mathf.Abs(x), hz - Mathf.Abs(z));
                    float y = 0.1f - 0.035f * (1f - Mathf.Clamp01(edge / 0.09f));   // bevelled edge
                    float chip = 0f;
                    foreach (var ch in chips) chip = Mathf.Max(chip, 1f - Mathf.Clamp01(new Vector2(x - ch.x, z - ch.y).magnitude / ch.z));
                    y -= chip * 0.05f;
                    v.Add(new Vector3(x, y, z));
                    float n = Fbm(x * 3f + h.Number * 5f, z * 3f, 2);
                    Color cc = Color.Lerp(grey, worn, (1f - Mathf.Clamp01(new Vector2(x * 1.6f, z + 0.9f).magnitude / 1.3f)) * 0.7f);   // polished where players stand
                    cc = Color.Lerp(cc, grey * 0.9f, Smooth(0.55f, 0.75f, n) * 0.4f);                                                 // weathering
                    cc = Color.Lerp(cc, dirt, Mathf.Max(chip, (1f - Mathf.Clamp01(edge / (0.06f + 0.12f * n))) * 0.75f));               // soil in the rim
                    col.Add(cc);
                }
            int w = nx + 1;
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    int a = j * w + i;
                    t.Add(a); t.Add(a + w); t.Add(a + 1); t.Add(a + 1); t.Add(a + w); t.Add(a + w + 1);
                }
            // The sides, a little rough, going down into the ground.
            var ring = new List<int>();
            for (int i = 0; i <= nx; i++) ring.Add(i);
            for (int j = 1; j <= nz; j++) ring.Add(j * w + nx);
            for (int i = nx - 1; i >= 0; i--) ring.Add(nz * w + i);
            for (int j = nz - 1; j >= 1; j--) ring.Add(j * w);
            int b0 = v.Count;
            foreach (int r in ring)
            {
                var p = v[r];
                Vector3 o = new Vector3(Mathf.Sign(p.x) * (Mathf.Abs(p.x) >= hx - 1e-3f ? 1f : 0f), 0f, Mathf.Sign(p.z) * (Mathf.Abs(p.z) >= hz - 1e-3f ? 1f : 0f));
                v.Add(p - Vector3.up * 0.02f); col.Add(dirt);
                v.Add(new Vector3(p.x, -0.35f, p.z) + o * 0.03f); col.Add(dirt * 0.8f);
            }
            for (int k = 0; k < ring.Count; k++)
            {
                int k2 = (k + 1) % ring.Count;
                int a = ring[k], b = ring[k2], a2 = b0 + k * 2, b2 = b0 + k2 * 2;
                // top edge to its own copy (a sharp corner), then the side down
                t.Add(a); t.Add(b); t.Add(a2); t.Add(b); t.Add(b2); t.Add(a2);
                t.Add(a2); t.Add(b2); t.Add(a2 + 1); t.Add(b2); t.Add(b2 + 1); t.Add(a2 + 1);
            }
            var mesh = Own(new Mesh { name = "Tee Pad" });
            mesh.SetVertices(v); mesh.SetColors(col); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Shapes.Tag(mesh, true, _ => Shapes.Plain);   // plain grey concrete; the fine detail noise gives it grain
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = OverlayMaterial;
        }

    }
}
