using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.World
{
    /// <summary>
    /// What makes a hole feel lived-in and full: winding walking paths with soft edges, curving
    /// lines of stones (natural granite ribs and old stone edging that follow the land), and
    /// undergrowth (shrubs and ferns) along the lane edges and under the trees. All of it is placed
    /// off the fairway, so every shot stays playable; the stones and shrubs shape the routes.
    /// Grouped in cells with a distance cut-off, so far-away detail costs nothing.
    /// </summary>
    public partial class WorldGenerator
    {
        [Tooltip("Shrubs and fern clumps across the course (0 for none).")]
        public int MaxUndergrowth = 900;
        [Tooltip("Curving stone lines per hole.")]
        public int StoneCurvesPerHole = 7;
        const float DensityCell = 36f;

        bool Sandy(HoleRecipe h) => h.Area == Area.RedRock || h.Area == Area.SlotCanyon || h.Area == Area.DesertRiver;

        // ------------------------------------------------------------------ paths

        /// <summary>
        /// A ribbon of trodden earth along points, slightly above the ground: dirt in the middle,
        /// fading to the ground's own colour at the edges, so it sits in the grass instead of on it.
        /// </summary>
        void Ribbon(string name, Transform parent, List<Vector2> pts, float width, bool sandy)
        {
            if (pts.Count < 2) return;
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            float[] across = { -1.6f, -0.55f, 0f, 0.55f, 1.6f };
            Color dirt = sandy ? new Color(0.74f, 0.56f, 0.40f, 0.9f) : new Color(0.62f, 0.53f, 0.40f, 0.85f);
            for (int s = 0; s < pts.Count; s++)
            {
                Vector2 d = (pts[Mathf.Min(s + 1, pts.Count - 1)] - pts[Mathf.Max(s - 1, 0)]).normalized;
                Vector2 side = new Vector2(d.y, -d.x);
                float w = width * (0.85f + 0.3f * Mathf.PerlinNoise(pts[s].x * 0.2f, pts[s].y * 0.2f));
                foreach (float a in across)
                {
                    Vector2 q = pts[s] + side * w * 0.5f * a;
                    float y = HeightAt(q.x, q.y);
                    v.Add(new Vector3(q.x, y + 0.04f, q.y));
                    float edge = Mathf.Clamp01(Mathf.Abs(a) - 0.55f);   // 0 inside, ~1 at the rim
                    var ground = GroundColor(q.x, q.y, y, Vector3.up, 1f);
                    // Worn in the middle, a little grass growing back near the edges.
                    var col = Color.Lerp(dirt * (0.92f + 0.16f * Mathf.PerlinNoise(q.x * 0.9f, q.y * 0.9f)), ground, edge);
                    col.a = 0.9f;
                    c.Add(col);
                }
                if (s > 0)
                {
                    int b = (s - 1) * across.Length, k = s * across.Length;
                    for (int j = 0; j < across.Length - 1; j++)
                    {
                        t.Add(b + j); t.Add(k + j); t.Add(b + j + 1);
                        t.Add(b + j + 1); t.Add(k + j); t.Add(k + j + 1);
                    }
                }
            }
            var mesh = Own(new Mesh { name = name });
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Shapes.Tag(mesh, true, col => col.r > col.g * 1.12f ? Shapes.DesertDirt : 0);
            AddMesh(name, parent, mesh, OverlayMaterial, false, false);
        }

        /// <summary>Points along a meandering curve from a to b, kept off water.</summary>
        List<Vector2> Meander(Vector2 a, Vector2 b, float amplitude, float waves, float seed, float step = 1.2f)
        {
            float len = Vector2.Distance(a, b);
            var pts = new List<Vector2>();
            if (len < 1f) return pts;
            Vector2 d = (b - a) / len, side = new Vector2(d.y, -d.x);
            int n = Mathf.Max(2, Mathf.CeilToInt(len / step));
            for (int s = 0; s <= n; s++)
            {
                float f = s / (float)n;
                float env = Mathf.Sin(f * Mathf.PI);   // pinned at both ends
                float off = (Mathf.Sin(f * Mathf.PI * waves + seed) * 0.7f + (Mathf.PerlinNoise(f * 3f + seed, seed) - 0.5f) * 0.9f) * amplitude * env;
                Vector2 p = Vector2.Lerp(a, b, f) + side * off;
                if (InWater(p.x, p.y) || UnderSlotRock(p.x, p.y)) continue;
                pts.Add(p);
            }
            return pts;
        }

        /// <summary>
        /// Walking paths: from each basket to the next tee, and a trail along each hole beside the
        /// fairway (the way players walk while their disc is in flight), wandering with the land.
        /// </summary>
        void BuildPaths(Transform parent)
        {
            var root = new GameObject("Paths").transform; root.SetParent(parent, false);
            for (int i = 0; i < Course.Holes.Count; i++)
            {
                var h = Course.Holes[i];
                bool sandy = Sandy(h);
                if (i + 1 < Course.Holes.Count)
                    Ribbon("Path to " + (i + 2), root, Meander(h.Basket + h.Direction * 3f, Course.Holes[i + 1].Tee - Course.Holes[i + 1].Direction * 2.5f, 3.4f, 2.6f, i * 3.1f), 1.5f, sandy);
                // The walking trail: off the tee to one side, along the edge of the fairway, back to the green.
                float sideSign = h.FeatureSide != 0 ? -h.FeatureSide : 1f;
                Vector2 side = Side(h) * sideSign;
                float edge = Course.FairwayHalfWidth * 0.75f;
                var trail = new List<Vector2>();
                Vector2 from = h.Tee - h.Direction * 1.6f + side * 1.15f, to = h.Basket - h.Direction * 4f + side * 3f;
                trail.Add(from); trail.Add(h.Tee + h.Direction * 1.2f + side * 1.5f); trail.Add(h.Tee + h.Direction * 7f + side * (edge * 0.55f));
                if (Features != null && Features.TrailThrough.TryGetValue(h.Number, out var through))
                {
                    // Through the drive-through tree: straight in one mouth and out the other.
                    Vector2 c = new Vector2(through.x, through.z);
                    Vector2 tin = c - h.Direction * 14f, tout = c + h.Direction * 14f;
                    trail.AddRange(Meander(h.Tee + h.Direction * 16f + side * edge, tin, 2.4f, 1.6f, i * 1.7f + 0.4f, 1.4f));
                    for (int s = 0; s <= 14; s++) trail.Add(Vector2.Lerp(tin, tout, s / 14f));
                    trail.AddRange(Meander(tout + h.Direction * 2f, to + side * edge * 0.6f, 2.4f, 1.6f, i * 2.3f, 1.4f));
                }
                else trail.AddRange(Meander(h.Tee + h.Direction * 16f + side * edge, to + side * edge * 0.6f, 4.6f, 3.4f, i * 1.7f + 0.4f, 1.4f));
                trail.Add(to);
                Ribbon("Trail " + (i + 1), root, Smooth(trail), 1.1f, sandy);
            }
        }

        /// <summary>On the stretch of trail through a drive-through tree (kept clear of plants).</summary>
        bool OnTunnelTrail(float x, float z)
        {
            if (Features == null) return false;
            foreach (var kv in Features.TrailThrough)
            {
                if (kv.Key < 1 || kv.Key > Course.Holes.Count) continue;
                Vector2 d = Course.Holes[kv.Key - 1].Direction, c = new Vector2(kv.Value.x, kv.Value.z), p = new Vector2(x, z) - c;
                if (Mathf.Abs(Vector2.Dot(p, d)) < 16f && Mathf.Abs(Vector2.Dot(p, new Vector2(d.y, -d.x))) < 3f) return true;
            }
            return false;
        }

        static List<Vector2> Smooth(List<Vector2> pts)
        {
            if (pts.Count < 3) return pts;
            var o = new List<Vector2> { pts[0] };
            for (int i = 1; i + 1 < pts.Count; i++) o.Add(pts[i - 1] * 0.25f + pts[i] * 0.5f + pts[i + 1] * 0.25f);
            o.Add(pts[pts.Count - 1]);
            return o;
        }

        // ------------------------------------------------------------------ stones and undergrowth

        class Cell { public List<CombineInstance> Rock = new List<CombineInstance>(), Wood = new List<CombineInstance>(), Leaves = new List<CombineInstance>(); }

        /// <summary>16-bit indices when the merged mesh is small enough: half the index memory and bandwidth.</summary>
        static IndexFormat IndexFormatFor(List<CombineInstance> parts)
        {
            long verts = 0;
            foreach (var p in parts) if (p.mesh != null) verts += p.mesh.vertexCount;
            return verts < 65000 ? IndexFormat.UInt16 : IndexFormat.UInt32;
        }

        Cell CellAt(Dictionary<Vector2Int, Cell> cells, float x, float z)
        {
            var key = new Vector2Int(Mathf.FloorToInt(x / DensityCell), Mathf.FloorToInt(z / DensityCell));
            if (!cells.TryGetValue(key, out var c)) { c = new Cell(); cells[key] = c; }
            return c;
        }

        IEnumerator BuildDensity(Transform parent)
        {
            if (!HasCourse) yield break;
            var rnd = new System.Random(Recipe.Seed * 13 + 5);
            float R() => (float)rnd.NextDouble();
            var cells = new Dictionary<Vector2Int, Cell>();

            // Stones of a few shapes and colours, used many times.
            var granite = new Mesh[4]; var red = new Mesh[4];
            for (int i = 0; i < 4; i++)
            {
                granite[i] = Own(Shapes.Boulder(Recipe.Seed * 41 + i, Recipe.Granite * (0.85f + 0.1f * i)));
                red[i] = Own(Shapes.Boulder(Recipe.Seed * 43 + i, Recipe.Sandstone * (0.9f + 0.07f * i)));
            }
            // Curving stone lines: arcs that follow the edge of the lane at varying distance,
            // stones touching, larger in the middle of a run, half sunk in the ground.
            int stones = 0;
            foreach (var h in Course.Holes)
            {
                var set = Sandy(h) ? red : granite;
                for (int k = 0; k < StoneCurvesPerHole; k++)
                {
                    float along0 = Mathf.Lerp(0.05f, 0.8f, R()), span = 0.12f + 0.2f * R();
                    float off = (Course.FairwayHalfWidth + 3f + R() * 10f) * (R() < 0.5f ? -1f : 1f);
                    float bow = (R() - 0.5f) * 10f, len = Vector2.Distance(h.Tee, h.Basket);
                    int n = Mathf.Max(4, Mathf.RoundToInt(len * span / 1.1f));
                    for (int s = 0; s < n; s++)
                    {
                        float f = s / (float)(n - 1);
                        Vector2 p = Vector2.Lerp(h.Tee, h.Basket, along0 + span * f) + Side(h) * (off + bow * Mathf.Sin(f * Mathf.PI) + (R() - 0.5f) * 0.6f);
                        if (FairwayWeight(p.x, p.y) > 0.35f || InWater(p.x, p.y) || UnderSlotRock(p.x, p.y)) continue;
                        float size = Mathf.Lerp(0.45f, 1.3f, Mathf.Sin(f * Mathf.PI)) * (0.7f + 0.6f * R());
                        var m = Matrix4x4.TRS(new Vector3(p.x, HeightAt(p.x, p.y) - size * 0.3f, p.y), Quaternion.Euler((R() - 0.5f) * 20f, R() * 360f, (R() - 0.5f) * 20f), new Vector3(size * (1f + 0.4f * R()), size * (0.6f + 0.3f * R()), size));
                        CellAt(cells, p.x, p.y).Rock.Add(new CombineInstance { mesh = set[rnd.Next(set.Length)], transform = m });
                        stones++;
                    }
                }
            }
            yield return null;

            // Undergrowth: shrubs and ferns in drifts along the lane edges and under the trees.
            var shrubsGreen = new Mesh[3]; var shrubsSage = new Mesh[3]; var ferns = new Mesh[3];
            for (int i = 0; i < 3; i++)
            {
                shrubsGreen[i] = Own(Shapes.Shrub(Recipe.Seed * 51 + i, 1.0f + 0.5f * i, new Color(0.28f, 0.38f, 0.20f)));
                shrubsSage[i] = Own(Shapes.Shrub(Recipe.Seed * 53 + i, 0.8f + 0.4f * i, new Color(0.46f, 0.50f, 0.38f)));
                ferns[i] = Own(Shapes.FernClump(Recipe.Seed * 57 + i, 0.7f + 0.25f * i, new Color(0.30f, 0.46f, 0.20f)));
            }
            int plants = 0, tries = 0;
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            foreach (var h in Course.Holes) { lo = Vector2.Min(lo, Vector2.Min(h.Tee, h.Basket)); hi = Vector2.Max(hi, Vector2.Max(h.Tee, h.Basket)); }
            lo -= Vector2.one * 50f; hi += Vector2.one * 50f;
            while (plants < MaxUndergrowth && tries++ < MaxUndergrowth * 30)
            {
                float x = Mathf.Lerp(lo.x, hi.x, R()), z = Mathf.Lerp(lo.y, hi.y, R());
                var hole = Course.Nearest(x, z, out float dist, out _);
                if (hole == null || dist > 55f) continue;
                float fair = FairwayWeight(x, z);
                if (fair > 0.25f || InWater(x, z) || UnderSlotRock(x, z)) continue;
                // Drifts: clumped by a noise field, densest just off the lane edge.
                float drift = Mathf.PerlinNoise(x * 0.05f + 17f, z * 0.05f);
                if (drift < 0.42f || R() > Mathf.Lerp(1f, 0.3f, Mathf.InverseLerp(10f, 55f, dist))) continue;
                if (OnTunnelTrail(x, z)) continue;
                float y = HeightAt(x, z);
                if (Mathf.Abs(HeightAt(x + 1f, z) - HeightAt(x - 1f, z)) > 1.0f) continue;   // not on cliffs
                bool sandy = Sandy(hole);
                bool shady = hole.Area == Area.Sequoia || hole.Area == Area.Stream || hole.Area == Area.Falls || hole.Area == Area.Pool;
                Mesh mesh = sandy ? shrubsSage[rnd.Next(3)] : (shady && R() < 0.7f ? ferns[rnd.Next(3)] : (R() < 0.2f ? ferns[rnd.Next(3)] : shrubsGreen[rnd.Next(3)]));
                if (sandy && R() < 0.2f) continue;   // the desert is a little sparser
                float s = 0.7f + 0.6f * R();
                var m = Matrix4x4.TRS(new Vector3(x, y - 0.05f, z), Quaternion.Euler(0f, R() * 360f, 0f), new Vector3(s, s * (0.8f + 0.4f * R()), s));
                var cell = CellAt(cells, x, z);
                cell.Wood.Add(new CombineInstance { mesh = mesh, subMeshIndex = 0, transform = m });
                cell.Leaves.Add(new CombineInstance { mesh = mesh, subMeshIndex = 1, transform = m });
                plants++;
            }
            yield return null;

            // The lane edges: from the tee on, clumps of shrubs around a boulder or two at the rim of
            // the fairway, alternating sides, so the lane is framed from the first step and a wide
            // throw has to find a gap. The line from tee to basket stays at least 6 m clear.
            int edgeClumps = 0;
            foreach (var h in Course.Holes)
            {
                var set = Sandy(h) ? red : granite;
                float len = Vector2.Distance(h.Tee, h.Basket);
                float half = Course.FairwayHalfWidth;
                for (float along = 6f; along < len - 6f; along += 7f + R() * 7f)
                {
                    float f = along / len;
                    float sideSign = R() < 0.5f ? -1f : 1f;
                    float off = Mathf.Max(6.5f, half * (0.75f + 0.5f * R()) * Mathf.Lerp(0.85f, 1.2f, f));
                    Vector2 c = Vector2.Lerp(h.Tee, h.Basket, f) + Side(h) * off * sideSign;
                    if (InWater(c.x, c.y) || UnderSlotRock(c.x, c.y) || Vector2.Distance(c, h.Basket) < 7f) continue;
                    var cell = CellAt(cells, c.x, c.y);
                    int rocks = rnd.Next(0, 3);
                    for (int k = 0; k < rocks; k++)
                    {
                        Vector2 p = c + new Vector2(R() - 0.5f, R() - 0.5f) * 2.4f;
                        float size = 0.5f + R() * 0.9f;
                        var m = Matrix4x4.TRS(new Vector3(p.x, HeightAt(p.x, p.y) - size * 0.3f, p.y), Quaternion.Euler((R() - 0.5f) * 20f, R() * 360f, (R() - 0.5f) * 20f), new Vector3(size * (1f + 0.4f * R()), size * (0.6f + 0.3f * R()), size));
                        cell.Rock.Add(new CombineInstance { mesh = set[rnd.Next(set.Length)], transform = m });
                        stones++;
                    }
                    bool shady = h.Area == Area.Sequoia || h.Area == Area.Stream || h.Area == Area.Falls || h.Area == Area.Pool;
                    int n = 2 + rnd.Next(4);
                    for (int k = 0; k < n; k++)
                    {
                        Vector2 p = c + new Vector2(R() - 0.5f, R() - 0.5f) * 4f;
                        if (Vector2.Distance(p, h.Tee) < 4f || OnTunnelTrail(p.x, p.y)) continue;
                        Mesh mesh = Sandy(h) ? shrubsSage[rnd.Next(3)] : (shady && R() < 0.5f ? ferns[rnd.Next(3)] : shrubsGreen[rnd.Next(3)]);
                        float s = 0.8f + 0.7f * R();
                        var m = Matrix4x4.TRS(new Vector3(p.x, HeightAt(p.x, p.y) - 0.05f, p.y), Quaternion.Euler(0f, R() * 360f, 0f), new Vector3(s, s * (0.8f + 0.4f * R()), s));
                        cell.Wood.Add(new CombineInstance { mesh = mesh, subMeshIndex = 0, transform = m });
                        cell.Leaves.Add(new CombineInstance { mesh = mesh, subMeshIndex = 1, transform = m });
                        plants++;
                    }
                    edgeClumps++;
                }
            }
            Debug.Log($"[DISX] Density: {edgeClumps} clumps framing the lanes");

            var root = new GameObject("Stones and undergrowth").transform; root.SetParent(parent, false);
            int groups = 0;
            foreach (var kv in cells)
            {
                var cell = kv.Value;
                var go = new GameObject("Detail " + kv.Key); go.transform.SetParent(root, false);
                var near = new List<Renderer>();
                // Stones and shrub stems share the landscape material, so they are drawn as one mesh
                // (one draw call less per cell). Only the stones stop a rolling disc: the collider
                // uses a stones-only mesh.
                if (cell.Rock.Count > 0 || cell.Wood.Count > 0)
                {
                    var both = new List<CombineInstance>(cell.Rock.Count + cell.Wood.Count);
                    both.AddRange(cell.Rock); both.AddRange(cell.Wood);
                    var ground = Own(new Mesh { name = "Stones and stems", indexFormat = IndexFormatFor(both) });
                    ground.CombineMeshes(both.ToArray(), true, true); ground.RecalculateBounds();
                    var shown = AddMesh("Stones and stems", go.transform, ground, LandscapeMaterial, false);
                    if (cell.Rock.Count > 0)
                    {
                        var rock = Own(new Mesh { name = "Stones", indexFormat = IndexFormatFor(cell.Rock) });
                        rock.CombineMeshes(cell.Rock.ToArray(), true, true); rock.RecalculateBounds();
                        shown.AddComponent<MeshCollider>().sharedMesh = rock;
                    }
                    near.Add(shown.GetComponent<Renderer>());
                }
                if (cell.Leaves.Count > 0)
                {
                    var leaves = Own(new Mesh { name = "Leaves", indexFormat = IndexFormatFor(cell.Leaves) });
                    leaves.CombineMeshes(cell.Leaves.ToArray(), true, true); leaves.RecalculateBounds();
                    near.Add(AddMesh("Leaves", go.transform, leaves, FoliageMaterial != null ? FoliageMaterial : LandscapeMaterial, false).GetComponent<Renderer>());
                }
                var lod = go.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(0.035f, near.ToArray()) });
                lod.RecalculateBounds();
                if (++groups % 8 == 0) yield return null;
            }
            Debug.Log($"[DISX] Density: {stones} stones in curving lines, {plants} shrubs and ferns, {groups} groups");
        }
    }
}
