using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>
    /// The shot-making pieces of a hole, placed in the throwing lane like a putt-putt course: a
    /// sandstone arch or a short rock tunnel to throw through, and boulders to bank off. Each hole
    /// gets a new arrangement that leaves more than one way to the basket: through the rock, around
    /// it, or off a boulder. Everything is made in code and has a collider; boulders are bouncy.
    /// </summary>
    public class LaneFeatures : MonoBehaviour
    {
        public Material RockMaterial;
        public Color Sandstone = new Color(0.74f, 0.42f, 0.24f);
        public Color Granite = new Color(0.62f, 0.60f, 0.55f);
        [Range(0f, 1f)] public float Bounciness = 0.45f;

        /// <summary>Course-space spots taken by features this hole (for keeping trees apart).</summary>
        public readonly List<Vector3> Occupied = new List<Vector3>();
        /// <summary>Where a hole's walking trail must pass through a feature (a drive-through tree), by hole number.</summary>
        public readonly Dictionary<int, Vector3> TrailThrough = new Dictionary<int, Vector3>();
        /// <summary>A short description of the hole's features, for the log and the card.</summary>
        public string Summary { get; private set; } = "";

        readonly List<GameObject> _placed = new List<GameObject>();
        readonly List<Mesh> _meshes = new List<Mesh>();
        PhysicsMaterial _bouncy;

        void OnDestroy() { foreach (var m in _meshes) if (m != null) Destroy(m); }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        GameObject Piece(string name, Mesh mesh, Transform course, Vector3 local, Quaternion rot, Vector3 scale, PhysicsMaterial pm, bool meshCollider = true)
        {
            _meshes.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(course, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            Shapes.SetMaterials(go.AddComponent<MeshRenderer>(), mesh, RockMaterial);
            if (meshCollider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                if (pm != null) mc.sharedMaterial = pm;
            }
            _placed.Add(go);
            return go;
        }

        /// <summary>Start a new course: forget the pieces of the last one (the world owns their objects).</summary>
        public void BeginCourse()
        {
            _placed.Clear();
            foreach (var m in _meshes) Kill(m);
            _meshes.Clear();
            Occupied.Clear();
            HoleSummaries.Clear();
            TrailThrough.Clear();
        }

        /// <summary>What each hole's lane holds, by hole number (for the log and the card).</summary>
        public readonly Dictionary<int, string> HoleSummaries = new Dictionary<int, string>();

        /// <summary>
        /// Lay out one hole's shot-makers from its recipe, under <paramref name="parent"/> (course
        /// space), standing on the ground given by <paramref name="height"/>.
        /// </summary>
        public void BuildHole(Transform parent, HoleRecipe hole, System.Func<float, float, float> height, int seed)
        {
            if (_bouncy == null)
                _bouncy = new PhysicsMaterial("Boulder") { bounciness = Bounciness, bounceCombine = PhysicsMaterialCombine.Maximum, dynamicFriction = 0.35f, staticFriction = 0.4f };
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            Vector3 tee = hole.Tee3, basket = hole.Basket3;
            Vector3 line = basket - tee;
            float len = line.magnitude;
            Vector3 dir = line / Mathf.Max(len, 1e-3f);
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Quaternion face = Quaternion.LookRotation(dir, Vector3.up);
            var parts = new List<string>();
            Vector3 On(Vector3 p, float sink) => new Vector3(p.x, height(p.x, p.z) - sink, p.z);

            float t = Mathf.Lerp(0.35f, 0.55f, R());
            switch (hole.Centrepiece)
            {
                case Centrepiece.Window:
                {
                    // A round rock window: in the pool hole it stands in the water, so the shot is
                    // through the hole and over the pool.
                    if (hole.Area == Area.Pool) t = 0.64f;
                    // Over the river it is a great sandstone fin, a window you could sail a boat through.
                    bool grand = hole.Area == Area.Pool;
                    float span = grand ? 6.5f + R() * 1.2f : 2.5f + R() * 0.8f;
                    float g = span / 2.9f;   // the fin scales with its window
                    Vector3 at = tee + dir * (len * t) + side * ((R() - 0.5f) * 1.2f);
                    Piece("Rock Window", Shapes.Arch(rnd.Next(), span, (1.3f + R() * 0.5f) * (grand ? 1.6f : 1f), Sandstone, true), parent, On(at, 0.3f), face * Quaternion.Euler(0f, (R() - 0.5f) * 14f, 0f), Vector3.one, null);
                    // The window is a hole worn through a fin of rock, not a ring on its own: rock
                    // walls run out from both sides of it and a mass of rock sits on top, so the clean
                    // line is through the hole and a miss must go round the end of the fin.
                    for (int w = -1; w <= 1; w += 2)
                    {
                        float wl = (3.4f + R() * 2.2f) * Mathf.Min(g, 1.4f), wh = span * (grand ? 3.2f + 0.5f * R() : 4.0f + 0.6f * R());
                        Vector3 wAt = at + side * w * (span * 1.05f + wl * 0.42f) - dir * (R() - 0.5f) * 0.6f;
                        Piece("Rock Window Wall", Shapes.Boulder(rnd.Next(), Sandstone * (0.92f + 0.1f * R()), 4), parent, On(wAt, -wh * 0.3f), face * Quaternion.Euler(0f, (R() - 0.5f) * 20f, 0f), new Vector3(wl, wh, (2.0f + R() * 0.8f) * g), null);
                        Piece("Rock Window Wall", Shapes.Boulder(rnd.Next(), Sandstone * (0.88f + 0.1f * R())), parent, On(wAt + side * w * wl * 0.55f, -wh * 0.18f), face * Quaternion.Euler(0f, R() * 360f, 0f), new Vector3(wl * 0.7f, wh * 0.7f, (1.8f + R() * 0.6f) * g), null);
                    }
                    Piece("Rock Window Cap", Shapes.Boulder(rnd.Next(), Sandstone * 0.95f, 4), parent, On(at, 0f) + Vector3.up * (span * 2.35f), face, new Vector3(span * 3.2f, span * 1.1f, 2.4f * g), null);
                    Occupied.Add(at);
                    parts.Add(hole.Area == Area.Pool ? "a great rock window over the river" : "a round rock window to thread");
                    break;
                }
                case Centrepiece.Tunnel:
                {
                    float span = 2.3f + R() * 0.7f;
                    float offset = (R() < 0.5f ? -1f : 1f) * (span + 1.5f + R() * 2f);
                    Vector3 at = tee + dir * (len * t) + side * offset;
                    Piece("Rock Tunnel", Shapes.Arch(rnd.Next(), span, 3.4f + R() * 1.5f, Sandstone), parent, On(at, 0.35f), face, Vector3.one, null);
                    Occupied.Add(at);
                    parts.Add($"a rock tunnel {(offset < 0 ? "left" : "right")} of the line");
                    break;
                }
                case Centrepiece.DoubleArch:
                {
                    // Two arches one behind the other, offset a little: line them up, or go around.
                    float span = 3f + R() * 1.2f;
                    Vector3 at = tee + dir * (len * t);
                    float shift = (R() - 0.5f) * 3f;
                    // Tall and narrow, standing high over the red sand: nothing like the low arches elsewhere.
                    Piece("Red Arch", Shapes.Arch(rnd.Next(), span, 1.2f, Sandstone), parent, On(at, 0.4f), face, new Vector3(1f, 1.9f, 1f), null);
                    Vector3 at2 = at + dir * (7f + R() * 4f) + side * shift;
                    Piece("Red Arch Beyond", Shapes.Arch(rnd.Next(), span * 1.25f, 1.4f, Sandstone * 0.95f), parent, On(at2, 0.4f), face * Quaternion.Euler(0f, (R() - 0.5f) * 18f, 0f), new Vector3(1f, 1.6f, 1f), null);
                    Occupied.Add(at); Occupied.Add(at2);
                    parts.Add("a double arch");
                    break;
                }
                case Centrepiece.TreeGap:
                {
                    // Two giant sequoias either side of the line: a five metre gap to thread.
                    float gap = 5f + R() * 1.5f;
                    Vector3 at = tee + dir * (len * t);
                    // The one on the walking trail's side is the giant of the grove, with a tunnel cut
                    // through its foot that the trail walks through.
                    float trailSide = hole.FeatureSide != 0f ? -Mathf.Sign(hole.FeatureSide) : 1f;
                    foreach (float sg in new[] { -1f, 1f })
                    {
                        bool drive = Mathf.Approximately(sg, trailSide);
                        const float tunnelW = 3.6f, tunnelH = 4.6f, giant = 1.35f;
                        var mesh = drive ? Shapes.Sequoia(rnd.Next(), out float r, tunnelW / giant, tunnelH / giant) : Shapes.Sequoia(rnd.Next(), out r);
                        float scale = drive ? giant : 1f;
                        Vector3 p = at + side * sg * (gap * 0.5f + r * scale);
                        // The tunnel (local x) runs along the lane.
                        Quaternion rot = drive ? Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up), Vector3.up) : Quaternion.Euler(0f, R() * 360f, 0f);
                        var go = Piece(drive ? "Tunnel Sequoia" : "Gap Sequoia", mesh, parent, On(p, 0.5f), rot, Vector3.one * scale, null, false);
                        if (drive)
                        {
                            // Solid either side of the tunnel and above it; open through it.
                            float rb = r * 1.02f;   // the trunk's own radius, so the colliders don't stand out into the gap
                            foreach (float zs in new[] { -1f, 1f })
                            {
                                var b = go.AddComponent<BoxCollider>();
                                float inner = tunnelW * 0.5f / scale;
                                b.center = new Vector3(0f, 3f, zs * (inner + (rb - inner) * 0.5f));
                                b.size = new Vector3(rb * 1.8f, 6f, rb - inner);
                            }
                            var roof = go.AddComponent<CapsuleCollider>();
                            roof.radius = r * 0.95f; roof.height = 76f; roof.center = new Vector3(0f, tunnelH / scale + 38f + 0.3f, 0f);
                            TrailThrough[hole.Number] = p;
                        }
                        else
                        {
                            var cap = go.AddComponent<CapsuleCollider>();
                            cap.radius = r * 0.95f; cap.height = 80f; cap.center = new Vector3(0f, 40f, 0f);
                        }
                        Occupied.Add(p);
                    }
                    parts.Add("a gap between two giant sequoias");
                    break;
                }
                case Centrepiece.Arch:
                {
                    // In the desert it is a long, low natural bridge over the dry wash.
                    bool bridge = hole.Area == Area.DesertRiver;
                    float span = bridge ? 6.5f + R() * 2f : 2.8f + R() * 1.4f;
                    Vector3 at = tee + dir * (len * t) + side * ((R() - 0.5f) * 1.5f);
                    Piece(bridge ? "Natural Bridge" : "Lane Arch", Shapes.Arch(rnd.Next(), span, (bridge ? 1.6f : 1f) + R() * 0.6f, Sandstone), parent, On(at, 0.4f), face * Quaternion.Euler(0f, (R() - 0.5f) * 20f, 0f), bridge ? new Vector3(1f, 0.62f, 1f) : Vector3.one, null);
                    Occupied.Add(at + side * span); Occupied.Add(at - side * span);
                    parts.Add(bridge ? "a long natural bridge to throw under" : "an arch to throw through");
                    break;
                }
                case Centrepiece.Bridge: parts.Add("the creek and its footbridge"); break;
                case Centrepiece.Erratics:
                {
                    // Two great granite boulders left by the ice, standing in the meadow either side of
                    // the line: a gap of four or five metres to throw between, or bank off.
                    float gap = 4.2f + R() * 1.2f;
                    Vector3 at = tee + dir * (len * t);
                    foreach (float sg in new[] { -1f, 1f })
                    {
                        float hgt = 6.5f + R() * 2.5f, wid = 4.6f + R() * 1.6f;   // the boulder shape stands about two thirds of its scale
                        Vector3 p = at + side * sg * (gap * 0.5f + wid * 0.8f) + dir * (R() - 0.5f) * 2f;
                        Piece("Erratic", Shapes.Boulder(rnd.Next(), Granite * (0.78f + 0.1f * R()), 4), parent, On(p, hgt * 0.12f), Quaternion.Euler(0f, R() * 360f, 0f), new Vector3(wid, hgt, wid * (0.8f + 0.3f * R())), _bouncy);
                        Occupied.Add(p);
                    }
                    // A smaller one off to the side, as erratics lie in groups.
                    Vector3 q = at + side * (R() < 0.5f ? -1f : 1f) * (gap + 7f + R() * 4f) + dir * (3f + R() * 4f);
                    float qs = 1.4f + R() * 0.8f;
                    Piece("Erratic", Shapes.Boulder(rnd.Next(), Granite, 4), parent, On(q, qs * 0.15f), Quaternion.Euler(0f, R() * 360f, 0f), new Vector3(qs * 1.3f, qs, qs * 1.1f), _bouncy);
                    Occupied.Add(q);
                    parts.Add("a gap between two great granite boulders");
                    break;
                }
                case Centrepiece.Gateway:
                {
                    // A granite gateway: two tall slabs leaning together with a boulder wedged between
                    // their tops, an opening about three metres wide to throw through.
                    float gap = 2.8f + R() * 0.6f;
                    Vector3 at = tee + dir * (len * t) + side * ((R() - 0.5f) * 1.2f);
                    float hgt = 6.2f + R() * 1.2f;
                    foreach (float sg in new[] { -1f, 1f })
                    {
                        Vector3 p = at + side * sg * (gap * 0.5f + 1.75f);
                        Quaternion lean = face * Quaternion.Euler(0f, (R() - 0.5f) * 10f, sg * (7f + R() * 4f));
                        Piece("Gateway Slab", Shapes.Boulder(rnd.Next(), Granite * (0.9f + 0.1f * R()), 4), parent, On(p, 0f) + Vector3.up * hgt * 0.2f, lean, new Vector3(2.4f, hgt, 3.6f + R() * 0.8f), _bouncy);
                    }
                    float cap = gap + 1.4f;
                    Piece("Gateway Chockstone", Shapes.Boulder(rnd.Next(), Granite * 0.97f, 4), parent, On(at, 0f) + Vector3.up * (hgt * 0.6f + 0.5f), face * Quaternion.Euler(0f, R() * 40f, 0f), new Vector3(cap, cap * 0.62f, cap * 0.8f), _bouncy);
                    Occupied.Add(at + side * gap); Occupied.Add(at - side * gap);
                    parts.Add("a granite gateway to throw through");
                    break;
                }
            }

            // Bank-shot boulders flanking the line past the centrepiece.
            Color rock = hole.Area == Area.RedRock || hole.Area == Area.SlotCanyon || hole.Area == Area.DesertRiver
                ? Color.Lerp(Sandstone, Granite, 0.35f) : Granite;
            for (int i = 0; i < hole.Boulders; i++)
            {
                float bt = Mathf.Lerp(0.55f, 0.92f, R());
                float s = (i % 2 == 0 ? 1f : -1f) * (3.5f + R() * 4f);
                Vector3 at = tee + dir * (len * bt) + side * s;
                if (Vector3.Distance(at, basket) < 4f) at += side * Mathf.Sign(s) * 3f;
                float size = 1.4f + R() * 1.6f;
                Piece("Bank Boulder", Shapes.Boulder(rnd.Next(), rock), parent, On(at, size * 0.18f),
                      Quaternion.Euler(0f, R() * 360f, 0f), new Vector3(size * 1.4f, size, size * 1.1f), _bouncy);
                Occupied.Add(at);
            }
            if (hole.Boulders > 0) parts.Add($"{hole.Boulders} boulders to bank off");
            if (hole.GuardBoulder && hole.Area != Area.Pool)
            {
                Vector3 at = basket - dir * (3.2f + R()) + side * ((R() - 0.5f) * 1.2f);
                float size = 1.1f + R() * 0.5f;
                Piece("Guard Boulder", Shapes.Boulder(rnd.Next(), rock), parent, On(at, size * 0.2f),
                      Quaternion.Euler(0f, R() * 360f, 0f), new Vector3(size * 1.6f, size, size), _bouncy);
                Occupied.Add(at);
                parts.Add("a boulder guarding the basket");
            }
            string summary = string.Join(", ", parts);
            HoleSummaries[hole.Number] = summary;
            Summary = summary;
        }
    }
}
