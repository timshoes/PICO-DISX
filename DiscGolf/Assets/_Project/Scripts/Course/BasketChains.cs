using System.Collections.Generic;
using DiscGolf.Flight;
using UnityEngine;

namespace DiscGolf.Course
{
    /// <summary>
    /// Real basket chains, made in code: two layers of chains hang from the top band and gather at a
    /// collar on the pole above the tray, each one a string of links. When a disc hits them they swing
    /// and settle. Replaces the plain "Chains" cylinder (its material is kept). The catch itself is
    /// still decided by <see cref="BasketCatch"/> from the disc's path.
    /// </summary>
    [RequireComponent(typeof(BasketCatch))]
    public class BasketChains : MonoBehaviour
    {
        public int OuterChains = 12;
        public int InnerChains = 8;
        public float BandY = 1.33f, CollarY = 0.84f;
        public float OuterRadius = 0.265f, InnerRadius = 0.17f, CollarRadius = 0.035f;
        [Tooltip("Length of one link (m).")]
        public float LinkLength = 0.034f;

        Transform _outer, _inner;
        float _energy, _phase, _dir = 1f;
        Quaternion _outerRest, _innerRest;

        void Start()
        {
            var old = transform.Find("Chains");
            Material mat = null;
            if (old != null)
            {
                var r = old.GetComponent<Renderer>();
                if (r != null) { mat = r.sharedMaterial; r.enabled = false; }
            }
            _outer = Layer("Outer Chains", OuterChains, OuterRadius, 0f, mat);
            _inner = Layer("Inner Chains", InnerChains, InnerRadius, 0.5f, mat);
            _outerRest = _outer.localRotation; _innerRest = _inner.localRotation;
            var c = GetComponent<BasketCatch>();
            c.Rattled += (disc, speed) => Hit(speed);
        }

        /// <summary>A disc hit the chains at this speed: they swing.</summary>
        public void Hit(float speed)
        {
            _energy = Mathf.Clamp(_energy + speed * 0.9f, 0f, 14f);
            _dir = Random.value < 0.5f ? -1f : 1f;
        }

        void Update()
        {
            if (_energy < 0.01f) return;
            _phase += Time.deltaTime * 11f;
            _energy *= Mathf.Exp(-Time.deltaTime * 2.6f);
            float a = Mathf.Sin(_phase) * _energy * _dir, b = Mathf.Sin(_phase * 1.37f + 1f) * _energy * 0.7f;
            _outer.localRotation = _outerRest * Quaternion.Euler(b * 0.4f, a, -b * 0.3f);
            _inner.localRotation = _innerRest * Quaternion.Euler(-b * 0.3f, -a * 0.8f, b * 0.4f);
        }

        Transform Layer(string name, int count, float topRadius, float offset, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, CollarY, 0f);   // swing about the collar
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < count; i++)
            {
                float ang = (i + offset) / count * Mathf.PI * 2f;
                Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 top = radial * topRadius + Vector3.up * (BandY - CollarY);
                Vector3 bottom = radial * CollarRadius;
                // Hanging chains bow inward and down between band and collar.
                Vector3 mid = (top + bottom) * 0.5f - radial * 0.035f - Vector3.up * 0.02f;
                Strand(v, n, t, top, mid, bottom, radial);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>One chain: links along a curve, alternating flat and edge-on, the way real chain hangs.</summary>
        void Strand(List<Vector3> v, List<Vector3> n, List<int> t, Vector3 a, Vector3 m, Vector3 b, Vector3 radial)
        {
            float len = 0f; Vector3 prev = a;
            for (int s = 1; s <= 20; s++) { Vector3 p = Bez(a, m, b, s / 20f); len += Vector3.Distance(prev, p); prev = p; }
            int links = Mathf.Max(4, Mathf.RoundToInt(len / LinkLength));
            Vector3 side0 = Vector3.Cross(Vector3.up, radial).normalized;
            for (int k = 0; k < links; k++)
            {
                float u0 = k / (float)links, u1 = (k + 1) / (float)links;
                Vector3 p0 = Bez(a, m, b, u0), p1 = Bez(a, m, b, u1);
                Vector3 along = (p1 - p0).normalized;
                Vector3 side = Vector3.ProjectOnPlane(side0, along).normalized;
                Vector3 face = Vector3.Cross(along, side);
                if (k % 2 == 1) { var tmp = side; side = face; face = -tmp; }   // every other link turned 90 degrees
                // A link: an oval ring of 6 segments, a flat band seen from both sides.
                const int seg = 6;
                float rl = LinkLength * 0.62f, rw = LinkLength * 0.36f, wire = 0.0026f;
                Vector3 c = (p0 + p1) * 0.5f;
                int b0 = v.Count;
                for (int j = 0; j < seg; j++)
                {
                    float th = j / (float)seg * Mathf.PI * 2f;
                    Vector3 dir = along * Mathf.Cos(th) * rl + side * Mathf.Sin(th) * rw;
                    Vector3 outN = (along * Mathf.Cos(th) / rl + side * Mathf.Sin(th) / rw).normalized;
                    v.Add(c + dir + outN * wire); n.Add((face + outN * 0.6f).normalized);
                    v.Add(c + dir - outN * wire); n.Add((face - outN * 0.6f).normalized);
                }
                for (int j = 0; j < seg; j++)
                {
                    int q = b0 + j * 2, r = b0 + ((j + 1) % seg) * 2;
                    Quad(t, q, r, r + 1, q + 1);
                }
            }
        }

        static void Quad(List<int> t, int a, int b, int c, int d)
        {
            t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d);
            t.Add(a); t.Add(c); t.Add(b); t.Add(a); t.Add(d); t.Add(c);   // both sides: no culling surprises
        }

        static Vector3 Bez(Vector3 a, Vector3 m, Vector3 b, float u) =>
            (1 - u) * (1 - u) * a + 2 * (1 - u) * u * m + u * u * b;
    }
}
