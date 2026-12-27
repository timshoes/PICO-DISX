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
        /// <summary>A short description of the hole's features, for the log and the card.</summary>
        public string Summary { get; private set; } = "";

        readonly List<GameObject> _placed = new List<GameObject>();
        readonly List<Mesh> _meshes = new List<Mesh>();
        PhysicsMaterial _bouncy;

        void OnDestroy() { foreach (var m in _meshes) if (m != null) Destroy(m); }

        void Clear()
        {
            foreach (var g in _placed) if (g != null) Destroy(g);
            _placed.Clear();
            foreach (var m in _meshes) if (m != null) Destroy(m);
            _meshes.Clear();
            Occupied.Clear();
        }

        GameObject Piece(string name, Mesh mesh, Transform course, Vector3 local, Quaternion rot, Vector3 scale, PhysicsMaterial pm)
        {
            _meshes.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(course, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = RockMaterial;
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            if (pm != null) mc.sharedMaterial = pm;
            _placed.Add(go);
            return go;
        }

        /// <summary>
        /// Lay out the features for a hole from <paramref name="tee"/> to <paramref name="basket"/>
        /// (both in course space, on the ground).
        /// </summary>
        public void Layout(Transform course, Vector3 tee, Vector3 basket, int seed)
        {
            Clear();
            if (_bouncy == null)
                _bouncy = new PhysicsMaterial("Boulder") { bounciness = Bounciness, bounceCombine = PhysicsMaterialCombine.Maximum, dynamicFriction = 0.35f, staticFriction = 0.4f };
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            Vector3 line = basket - tee; line.y = 0f;
            float len = line.magnitude;
            if (len < 12f) { Summary = "open"; return; }
            Vector3 dir = line / len;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Quaternion face = Quaternion.LookRotation(dir, Vector3.up);
            var parts = new List<string>();

            // The centrepiece: an arch across the line (throw through it), or a rock tunnel set to
            // one side so the straight line is open but the tunnel is the shorter, braver route.
            float pick = R();
            bool tunnel = pick < 0.3f, window = pick >= 0.3f && pick < 0.6f;
            float t = Mathf.Lerp(0.35f, 0.6f, R());
            if (window)
            {
                // A round rock window standing in the lane: thread the hole, or go around it.
                float span = 2.4f + R() * 0.9f;
                Vector3 at = tee + dir * (len * t) + side * ((R() - 0.5f) * 1.2f);
                var mesh = Shapes.Arch(rnd.Next(), span, 1.3f + R() * 0.5f, Sandstone, true);
                Piece("Rock Window", mesh, course, at + Vector3.down * 0.3f, face * Quaternion.Euler(0f, (R() - 0.5f) * 16f, 0f), Vector3.one, null);
                Occupied.Add(at);
                parts.Add("a round rock window to thread");
            }
            else if (tunnel)
            {
                float span = 2.2f + R() * 0.8f;
                float offset = (R() < 0.5f ? -1f : 1f) * (span + 1.5f + R() * 2f);
                Vector3 at = tee + dir * (len * t) + side * offset;
                var mesh = Shapes.Arch(rnd.Next(), span, 3.2f + R() * 1.5f, Sandstone);
                Piece("Rock Tunnel", mesh, course, at + Vector3.down * 0.35f, face, Vector3.one, null);
                Occupied.Add(at);
                parts.Add($"a rock tunnel {(offset < 0 ? "left" : "right")} of the line");
            }
            else
            {
                float span = 2.6f + R() * 1.6f;
                Vector3 at = tee + dir * (len * t) + side * ((R() - 0.5f) * 1.5f);
                var mesh = Shapes.Arch(rnd.Next(), span, 1f + R() * 0.6f, Sandstone);
                Piece("Lane Arch", mesh, course, at + Vector3.down * 0.4f, face * Quaternion.Euler(0f, (R() - 0.5f) * 20f, 0f), Vector3.one, null);
                Occupied.Add(at + side * span); Occupied.Add(at - side * span);
                parts.Add("an arch to throw through");
            }

            // Bank-shot boulders: flanking the line past the centrepiece, angled so a disc that
            // hits them comes back toward the basket.
            int boulders = 2 + rnd.Next(3);
            for (int i = 0; i < boulders; i++)
            {
                float bt = Mathf.Lerp(0.55f, 0.92f, R());
                float s = (i % 2 == 0 ? 1f : -1f) * (3f + R() * 3.5f);
                Vector3 at = tee + dir * (len * bt) + side * s;
                if (Vector3.Distance(at, basket) < 4f) at += side * Mathf.Sign(s) * 3f;
                float size = 1.4f + R() * 1.6f;
                var mesh = Shapes.Boulder(rnd.Next(), Granite);
                Piece("Bank Boulder", mesh, course, at + Vector3.down * size * 0.18f,
                      Quaternion.Euler(0f, R() * 360f, 0f), new Vector3(size * 1.4f, size, size * 1.1f), _bouncy);
                Occupied.Add(at);
            }
            parts.Add($"{boulders} boulders to bank off");

            // Sometimes a boulder guards the front of the basket: go over, around, or bank in.
            if (R() < 0.45f && len > 20f)
            {
                Vector3 at = basket - dir * (3.2f + R()) + side * ((R() - 0.5f) * 1.2f);
                float size = 1.1f + R() * 0.5f;
                Piece("Guard Boulder", Shapes.Boulder(rnd.Next(), Granite), course, at + Vector3.down * size * 0.2f,
                      Quaternion.Euler(0f, R() * 360f, 0f), new Vector3(size * 1.6f, size, size), _bouncy);
                Occupied.Add(at);
                parts.Add("a boulder guarding the basket");
            }
            Summary = string.Join(", ", parts);
            Debug.Log($"[DISX] Lane: {Summary}");
        }
    }
}
