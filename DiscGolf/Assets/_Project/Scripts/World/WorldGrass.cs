using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>
    /// Ground cover near the holes: clumps of grass blades in the rough, wildflowers in the meadow,
    /// ferns under the sequoias and dry bunchgrass in the desert. The fairways stay mown. Pure
    /// geometry with baked colours, merged into a few meshes, so it costs draw calls once per area.
    /// </summary>
    public partial class WorldGenerator
    {
        [Tooltip("Grass clumps scattered around the holes (fewer on lighter headsets).")]
        public int MaxGrassClumps = 12000;

        IEnumerator BuildGrass(Transform parent)
        {
            if (!HasCourse || MaxGrassClumps <= 0) yield break;
            var rnd = new System.Random(Recipe.Seed * 7 + 3);
            float R() => (float)rnd.NextDouble();
            // Bounds of the course plus a margin.
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            foreach (var h in Course.Holes) { lo = Vector2.Min(lo, Vector2.Min(h.Tee, h.Basket)); hi = Vector2.Max(hi, Vector2.Max(h.Tee, h.Basket)); }
            lo -= Vector2.one * 40f; hi += Vector2.one * 40f;

            const float cell = 48f;  // one mesh per 48 m square, so distant ones are culled
            var buckets = new Dictionary<Vector2Int, (List<Vector3> v, List<Color> c, List<int> t, List<Vector3> n)>();
            int placed = 0, tries = 0;
            while (placed < MaxGrassClumps && tries < MaxGrassClumps * 14)
            {
                tries++;
                float x = Mathf.Lerp(lo.x, hi.x, R()), z = Mathf.Lerp(lo.y, hi.y, R());
                var hole = Course.Nearest(x, z, out float dist, out _);
                if (hole == null || dist > 38f) continue;
                if (InWater(x, z)) continue;
                float fair = FairwayWeight(x, z);
                if (fair > 0.8f) continue;                          // the mown fairway
                // Denser just off the fairway edge, thinning out into the trees.
                if (R() > Mathf.Lerp(1f, 0.25f, Smooth(14f, 38f, dist))) continue;
                float y = HeightAt(x, z);
                float sx = HeightAt(x + 0.7f, z) - HeightAt(x - 0.7f, z), sz = HeightAt(x, z + 0.7f) - HeightAt(x, z - 0.7f);
                Vector3 n = new Vector3(-sx / 1.4f, 1f, -sz / 1.4f).normalized;
                if (n.y < 0.8f) continue;                            // too steep: bare rock
                Color ground = GroundColor(x, z, y, n, 1f);
                var key = new Vector2Int(Mathf.FloorToInt(x / cell), Mathf.FloorToInt(z / cell));
                if (!buckets.TryGetValue(key, out var b)) { b = (new List<Vector3>(), new List<Color>(), new List<int>(), new List<Vector3>()); buckets[key] = b; }
                Vector3 at = new Vector3(x, y - 0.03f, z);
                bool sandy = hole.Area == Area.RedRock || hole.Area == Area.SlotCanyon || hole.Area == Area.DesertRiver;
                if (sandy)
                {
                    if (R() > 0.35f) continue;
                    Clump(b, at, rnd, 9, 0.35f, 0.6f, new Color(0.55f, 0.50f, 0.28f, 0.5f), new Color(0.86f, 0.78f, 0.48f, 1f), 0.25f);
                }
                else if (hole.Area == Area.Sequoia && R() < 0.5f)
                    Fern(b, at, rnd);
                else
                {
                    // Blades take the ground's own colour, a shade darker at the root and sunlit at the tip.
                    Color root = ground * 0.55f; root.a = 0.35f;
                    Color tip = Color.Lerp(ground * 1.25f, new Color(0.72f, 0.78f, 0.36f), 0.25f + 0.2f * R()); tip.a = 1f;
                    float tall = Mathf.Lerp(0.30f, 0.70f, Smooth(4f, 30f, dist)) * (0.7f + 0.6f * R());
                    Clump(b, at, rnd, 10, tall, 0.45f, root, tip, 0.2f);
                    bool flowers = hole.Area == Area.Meadow || hole.Area == Area.Overlook || (hole.Area == Area.Falls && R() < 0.3f);
                    if (flowers && R() < 0.45f)
                    {
                        Color petal = R() < 0.5f ? new Color(0.92f, 0.78f, 0.20f) : (R() < 0.6f ? new Color(0.56f, 0.40f, 0.78f) : new Color(0.95f, 0.93f, 0.88f));
                        for (int k = 0, m = 1 + rnd.Next(3); k < m; k++)
                            Flower(b, at + new Vector3(R() - 0.5f, 0f, R() - 0.5f) * 0.4f, rnd, tall * (0.9f + 0.4f * R()), petal);
                    }
                }
                placed++;
                if (placed % 1500 == 0) yield return null;
            }
            // The mown fairway is not a bare plane: short, scattered tufts along every hole, thickest
            // near the tee and the basket where a player stands and looks down.
            int tufts = MaxGrassClumps / 2, laid = 0;
            for (int k = 0; k < tufts * 4 && laid < tufts; k++)
            {
                var h = Course.Holes[k % Course.Holes.Count];
                float u = R(); u = u < 0.5f ? u * u * 2f : 1f - (1f - u) * (1f - u) * 2f;   // more at the ends
                Vector2 d = h.Basket - h.Tee, sd = new Vector2(-d.y, d.x).normalized;
                Vector2 q = h.Tee + d * u + sd * ((R() - 0.5f) * 16f);
                if (FairwayWeight(q.x, q.y) <= 0.8f || InWater(q.x, q.y) || Vector2.Distance(q, h.Tee) < 3.2f) continue;
                if (h.Area == Area.RedRock || h.Area == Area.SlotCanyon || h.Area == Area.DesertRiver) continue;
                float y = HeightAt(q.x, q.y);
                Color ground = GroundColor(q.x, q.y, y, Vector3.up, 1f);
                var key = new Vector2Int(Mathf.FloorToInt(q.x / cell), Mathf.FloorToInt(q.y / cell));
                if (!buckets.TryGetValue(key, out var b)) { b = (new List<Vector3>(), new List<Color>(), new List<int>(), new List<Vector3>()); buckets[key] = b; }
                Color root = ground * 0.6f; root.a = 0.4f;
                Color tip = Color.Lerp(ground * 1.2f, new Color(0.62f, 0.72f, 0.32f), 0.2f); tip.a = 1f;
                Clump(b, new Vector3(q.x, y - 0.02f, q.y), rnd, 6, 0.09f + 0.08f * R(), 0.3f, root, tip, 0.1f);
                laid++;
            }
            var root2 = new GameObject("Ground Cover").transform;
            root2.SetParent(parent, false);
            foreach (var kv in buckets)
            {
                var b = kv.Value;
                if (b.v.Count == 0) continue;
                var mesh = new Mesh { name = "Grass " + kv.Key };
                if (b.v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(b.v); mesh.SetColors(b.c); mesh.SetNormals(b.n); mesh.SetTriangles(b.t, 0);
                // uv: no scanned surface on blades; uv2: how far each vertex sways in the wind (m).
                var uv = new Vector2[b.v.Count]; var sway = new Vector2[b.v.Count];
                for (int i = 0; i < uv.Length; i++)
                {
                    Vector3 q = b.v[i];
                    uv[i] = new Vector2(0f, Shapes.Plain);
                    sway[i] = new Vector2(Mathf.Clamp01((q.y - HeightAt(q.x, q.z)) / 0.7f) * 0.07f, 0f);
                }
                mesh.uv = uv; mesh.uv2 = sway;
                mesh.RecalculateBounds();
                AddMesh("Grass " + kv.Key, root2, Own(mesh), LandscapeMaterial, false, false);
            }
            Debug.Log($"[DISX] Ground cover: {placed} clumps in {buckets.Count} meshes");
        }

        /// <summary>A clump of thin, leaning blades, each a two-sided triangle.</summary>
        static void Clump((List<Vector3> v, List<Color> c, List<int> t, List<Vector3> n) b, Vector3 at, System.Random rnd, int blades, float height, float spread, Color root, Color tip, float width)
        {
            float R() => (float)rnd.NextDouble();
            for (int i = 0; i < blades; i++)
            {
                float a = R() * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 side = new Vector3(-d.z, 0f, d.x) * (width * 0.25f * (0.6f + 0.8f * R()));
                Vector3 foot = at + d * (R() * spread * 0.35f);
                float h = height * (0.6f + 0.6f * R());
                Vector3 top = foot + d * (h * (0.25f + 0.45f * R())) + Vector3.up * h;
                Tri(b, foot - side, foot + side, top, root, root, tip);
            }
        }

        /// <summary>A small fern: a ring of arching fronds.</summary>
        static void Fern((List<Vector3> v, List<Color> c, List<int> t, List<Vector3> n) b, Vector3 at, System.Random rnd)
        {
            float R() => (float)rnd.NextDouble();
            Color root = new Color(0.06f, 0.16f, 0.05f, 0.35f), tip = new Color(0.26f, 0.46f, 0.14f, 1f);
            int fronds = 6 + rnd.Next(4);
            float len = 0.6f + R() * 0.5f;
            for (int i = 0; i < fronds; i++)
            {
                float a = (i + R() * 0.4f) / fronds * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 side = new Vector3(-d.z, 0f, d.x) * 0.12f;
                Vector3 mid = at + d * len * 0.5f + Vector3.up * len * 0.55f;
                Vector3 end = at + d * len + Vector3.up * len * 0.2f;
                Tri(b, at - side * 0.3f, at + side * 0.3f, mid, root, root, tip);
                Tri(b, mid - side, mid + side, end, tip, tip, tip * 0.85f);
            }
        }

        /// <summary>A flower: a thin stem and a small star of petals on top.</summary>
        static void Flower((List<Vector3> v, List<Color> c, List<int> t, List<Vector3> n) b, Vector3 at, System.Random rnd, float height, Color petal)
        {
            Color stem = new Color(0.18f, 0.34f, 0.10f, 0.5f);
            Vector3 top = at + Vector3.up * height;
            Tri(b, at + new Vector3(-0.008f, 0f, 0f), at + new Vector3(0.008f, 0f, 0f), top, stem, stem, stem);
            petal.a = 1f;
            Color centre = Color.Lerp(petal, new Color(0.95f, 0.75f, 0.2f), 0.5f); centre.a = 1f;
            float r = 0.045f + (float)rnd.NextDouble() * 0.03f;
            float spin = (float)rnd.NextDouble() * 6f;
            for (int i = 0; i < 5; i++)
            {
                float a0 = spin + i / 5f * Mathf.PI * 2f, a1 = a0 + 0.6f;
                Vector3 p0 = top + new Vector3(Mathf.Cos(a0), 0.15f, Mathf.Sin(a0)) * r;
                Vector3 p1 = top + new Vector3(Mathf.Cos(a1), 0.15f, Mathf.Sin(a1)) * r;
                Tri(b, top, p0, p1, centre, petal, petal);
            }
        }

        /// <summary>A two-sided triangle with upward normals, so it shades like the ground it grows from.</summary>
        static void Tri((List<Vector3> v, List<Color> c, List<int> t, List<Vector3> n) b, Vector3 p0, Vector3 p1, Vector3 p2, Color c0, Color c1, Color c2)
        {
            int i = b.v.Count;
            b.v.Add(p0); b.v.Add(p1); b.v.Add(p2);
            b.c.Add(c0); b.c.Add(c1); b.c.Add(c2);
            Vector3 up = Vector3.up;
            b.n.Add(up); b.n.Add(up); b.n.Add(up);
            b.t.Add(i); b.t.Add(i + 1); b.t.Add(i + 2);
            b.t.Add(i); b.t.Add(i + 2); b.t.Add(i + 1);
        }
    }
}
