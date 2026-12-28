using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>
    /// Trees and undergrowth built from foliage cards (sprays painted by FoliageAtlas) on real
    /// branch structure: whorls of drooping branches on a conifer, limbs with spray clusters on a
    /// sequoia, leafy domes for shrubs, fronds for ferns. Every seed is a different plant.
    /// Meshes have two submeshes: 0 bark and wood (landscape material), 1 foliage (foliage material).
    /// </summary>
    public static partial class Shapes
    {
        /// <summary>Set by the world generator: the material for submesh 1 of the foliage meshes.</summary>
        public static Material FoliageMaterial;

        public const int FirSpray = 0, SequoiaSpray = 1, LeafCluster = 2, FernFrond = 3;

        /// <summary>Gives a renderer its materials: the landscape one, plus foliage for submesh 1.</summary>
        public static void SetMaterials(Renderer r, Mesh mesh, Material main)
        {
            if (mesh != null && mesh.subMeshCount > 1 && FoliageMaterial != null) r.sharedMaterials = new[] { main, FoliageMaterial };
            else r.sharedMaterial = main;
        }

        /// <summary>Collects foliage cards: positions, crown normals, tints, atlas uvs and sway.</summary>
        public class Cards
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<Vector2> UV = new List<Vector2>(), Sway = new List<Vector2>();
            public readonly List<int> T = new List<int>();
            /// <summary>Where normals point away from: (0, y + drop, 0) by default, a tree's axis.</summary>
            public System.Func<Vector3, Vector3> NormalAt = p => (p - new Vector3(0f, p.y - 1.2f, 0f)).normalized;
            public System.Func<Vector3, float> SwayAt = p => 0f;

            /// <summary>
            /// One card: from <paramref name="b"/> along <paramref name="d"/> for <paramref name="len"/>,
            /// <paramref name="width"/> across <paramref name="s"/>; the tile's stem at the base.
            /// </summary>
            public void Add(Vector3 b, Vector3 d, Vector3 s, float len, float width, int tile, Color tintBase, Color tintTip, float flutter)
            {
                float u0 = (tile % 2) * 0.5f + 0.004f, u1 = u0 + 0.492f;
                float v0 = (tile < 2 ? 0.5f : 0f) + 0.004f, v1 = v0 + 0.492f;
                int i = V.Count;
                Vector3 tip = b + d * len, hw = s * (width * 0.5f);
                Vector3[] p = { b - hw, b + hw, tip + hw, tip - hw };
                Vector2[] uv = { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
                for (int k = 0; k < 4; k++)
                {
                    V.Add(p[k]); UV.Add(uv[k]);
                    N.Add(NormalAt(p[k]));
                    bool atTip = k >= 2;
                    C.Add(atTip ? tintTip : tintBase);
                    Sway.Add(new Vector2(SwayAt(p[k]) + (atTip ? len * 0.03f : 0f), atTip ? flutter : 0f));
                }
                T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (V.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetUVs(0, UV); m.SetUVs(1, Sway); m.SetTriangles(T, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        /// <summary>Bark and foliage into one mesh with two submeshes.</summary>
        public static Mesh Join(string name, Mesh bark, Mesh foliage)
        {
            if (bark.uv2 == null || bark.uv2.Length != bark.vertexCount) bark.uv2 = new Vector2[bark.vertexCount];
            if (bark.colors == null || bark.colors.Length != bark.vertexCount) { var c = new Color[bark.vertexCount]; for (int i = 0; i < c.Length; i++) c[i] = Color.gray; bark.colors = c; }
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(new[] { new CombineInstance { mesh = bark }, new CombineInstance { mesh = foliage } }, false, false);
            m.RecalculateBounds();
            Object.DestroyImmediate(bark); Object.DestroyImmediate(foliage);
            return m;
        }

        /// <summary>A unit vector perpendicular to d, rolled by deg around d from the horizontal.</summary>
        static Vector3 Across(Vector3 d, float rollDeg)
        {
            Vector3 h = Vector3.Cross(Vector3.up, d); if (h.sqrMagnitude < 1e-4f) h = Vector3.right;
            h.Normalize();
            return Quaternion.AngleAxis(rollDeg, d) * h;
        }

        /// <summary>
        /// A conifer of the Sierra (white fir, red fir, pine): a straight tapering trunk, whorls of
        /// branches that droop low down and lift near the top, every branch a few needle sprays.
        /// Light passes through the gaps and the outline is ragged. About 9 to 15 m tall.
        /// </summary>
        public static Mesh ConiferReal(int seed, float sizeScale = 1f)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            float height = (9f + R() * 6f) * sizeScale;
            float widest = (2.2f + R() * 1.1f) * Mathf.Sqrt(sizeScale);
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            Color bark = new Color(0.36f, 0.26f, 0.19f, 0.6f);
            Cone(v, c, t, 0f, 0.26f * Mathf.Sqrt(sizeScale) + R() * 0.06f, 0.04f, height * 0.97f, 8, bark, bark * 0.85f, 0f, rnd);
            var trunk = new Mesh { name = "Bark" };
            trunk.SetVertices(v); trunk.SetColors(c); trunk.SetTriangles(t, 0); trunk.RecalculateNormals();
            Tag(trunk, true, _ => Bark);
            var sway = new Vector2[v.Count];
            for (int i = 0; i < sway.Length; i++) sway[i] = new Vector2(Mathf.Pow(Mathf.Clamp01(v[i].y / height), 1.6f) * 0.18f, 0f);
            trunk.uv2 = sway;

            var cards = new Cards
            {
                NormalAt = p => (p - new Vector3(0f, p.y - 1.0f, 0f) + Vector3.up * 0.3f).normalized,
                SwayAt = p => Mathf.Pow(Mathf.Clamp01(p.y / height), 1.6f) * 0.18f,
            };
            // Each tree its own green: some bluer (firs), some yellower (pines); new growth paler.
            float hue = R(), dry = R() * 0.06f;
            Color baseTint = Color.Lerp(new Color(0.17f, 0.26f, 0.19f), new Color(0.22f, 0.27f, 0.14f), hue);
            Color tipTint = Color.Lerp(new Color(0.30f, 0.42f, 0.30f), new Color(0.38f, 0.44f, 0.22f), hue) + new Color(dry, dry * 0.6f, 0f);
            float y0 = height * (0.16f + R() * 0.12f), spin = R() * 6.3f;
            for (float y = y0; y < height - 0.5f; y += (0.42f + R() * 0.2f) * Mathf.Sqrt(sizeScale))
            {
                float f = (y - y0) / (height - y0);
                int n = 4 + rnd.Next(3);
                spin += 0.7f + R() * 0.4f;
                for (int k = 0; k < n; k++)
                {
                    if (R() < 0.12f && f < 0.6f) continue;   // a missing branch: gaps in the crown
                    float az = spin + (k + (R() - 0.5f) * 0.5f) / n * Mathf.PI * 2f;
                    float len = (widest * Mathf.Pow(1f - f, 0.85f) + 0.35f) * (0.75f + 0.5f * R());
                    float pitch = Mathf.Lerp(-24f, 28f, f) + (R() - 0.5f) * 12f;
                    Vector3 out_ = new Vector3(Mathf.Cos(az), 0f, Mathf.Sin(az));
                    Vector3 d = Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, out_)) * out_;
                    Vector3 b = new Vector3(0f, y, 0f) + out_ * 0.12f;
                    float shade = 0.85f + 0.3f * R();
                    Color cb = baseTint * shade; cb.a = 0.15f + 0.25f * f;
                    Color ct = tipTint * shade; ct.a = 1f;
                    float roll = (R() - 0.5f) * 30f;
                    cards.Add(b, d, Across(d, roll), len * 1.05f, len * 0.62f, FirSpray, cb, ct, 0.025f);
                    cards.Add(b + Vector3.up * 0.05f, (d + Vector3.down * 0.15f).normalized, Across(d, roll + 70f + R() * 30f), len * 0.9f, len * 0.45f, FirSpray, cb, ct, 0.02f);
                    if (len > 1.5f)
                    {
                        // A side spray from part-way along, angled away: fuller, less flat branches.
                        Vector3 mid = b + d * len * (0.35f + 0.2f * R());
                        Vector3 d2 = (Quaternion.AngleAxis((R() < 0.5f ? -1f : 1f) * (30f + R() * 25f), Vector3.up) * d + Vector3.down * 0.1f).normalized;
                        cards.Add(mid, d2, Across(d2, (R() - 0.5f) * 40f), len * 0.6f, len * 0.5f, FirSpray, Color.Lerp(cb, ct, 0.4f), ct, 0.03f);
                    }
                }
            }
            // The leader: a few upright sprays at the very top.
            Color lb = baseTint; lb.a = 0.6f; Color lt = tipTint * 1.1f; lt.a = 1f;
            for (int k = 0; k < 3; k++)
            {
                float a = k * 2.1f + R();
                Vector3 d = (Vector3.up * 3f + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a))).normalized;
                cards.Add(new Vector3(0f, height - 1.1f, 0f), d, Across(d, k * 60f), 1.3f, 0.7f, FirSpray, lb, lt, 0.03f);
            }
            return Join("Conifer " + seed, trunk, cards.ToMesh("Needles"));
        }

        /// <summary>A cluster of sequoia sprays around a point on a limb, pointing outward.</summary>
        static void SprayCluster(Cards cards, Vector3 at, Vector3 outward, float size, System.Random rnd, Color baseTint, Color tipTint)
        {
            float R() => (float)rnd.NextDouble();
            int n = 10 + rnd.Next(4);
            for (int k = 0; k < n; k++)
            {
                Vector3 d = (outward + new Vector3(R() - 0.5f, R() * 0.6f - 0.15f, R() - 0.5f) * 1.6f).normalized;
                float len = size * (0.8f + 0.5f * R());
                Color cb = baseTint * (0.9f + 0.2f * R()); cb.a = 0.35f;
                Color ct = tipTint * (0.9f + 0.2f * R()); ct.a = 1f;
                cards.Add(at - d * len * 0.35f, d, Across(d, (R() - 0.5f) * 90f), len, len * 0.75f, SequoiaSpray, cb, ct, 0.03f);
            }
        }

        /// <summary>
        /// A shrub (manzanita, ceanothus, young oak): a few crooked stems and a dome of leaf sprays,
        /// thinner at the edges so it sits in the grass rather than on it. 0.6 to 2.5 m.
        /// </summary>
        public static Mesh Shrub(int seed, float size, Color tint)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            Color wood = new Color(0.40f, 0.24f, 0.17f, 0.5f);
            for (int k = 0; k < 3; k++)
            {
                float a = R() * 6.3f;
                Tube(v, c, t, Vector3.zero, new Vector3(Mathf.Cos(a), 2f, Mathf.Sin(a)).normalized * size * 0.6f, 0.03f * size + 0.01f, 0.01f, wood);
            }
            var stems = new Mesh { name = "Stems" };
            stems.SetVertices(v); stems.SetColors(c); stems.SetTriangles(t, 0); stems.RecalculateNormals();
            Tag(stems, true, _ => Bark);
            var cards = new Cards
            {
                NormalAt = p => (p - new Vector3(0f, -size * 0.3f, 0f)).normalized,
                SwayAt = p => Mathf.Clamp01(p.y / size) * 0.05f,
            };
            int n = 10 + Mathf.RoundToInt(size * 8f);
            for (int k = 0; k < n; k++)
            {
                float a = R() * 6.3f, up = Mathf.Lerp(0.15f, 1.2f, Mathf.Sqrt(R()));
                Vector3 d = new Vector3(Mathf.Cos(a), up, Mathf.Sin(a)).normalized;
                float len = size * (0.55f + 0.35f * R());
                Color cb = tint * (0.55f + 0.15f * R()); cb.a = 0.3f;
                Color ct = tint * (0.95f + 0.25f * R()); ct.a = 1f;
                cards.Add(d * size * 0.08f, d, Across(d, (R() - 0.5f) * 120f), len, len * 0.9f, LeafCluster, cb, ct, 0.02f);
            }
            return Join("Shrub " + seed, stems, cards.ToMesh("Leaves"));
        }

        /// <summary>A clump of ferns: fronds arching out from one crown. 0.5 to 1.2 m.</summary>
        public static Mesh FernClump(int seed, float size, Color tint)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var cards = new Cards
            {
                NormalAt = p => (p + Vector3.up * size * 0.5f).normalized,
                SwayAt = p => Mathf.Clamp01(p.magnitude / size) * 0.06f,
            };
            int n = 7 + rnd.Next(5);
            for (int k = 0; k < n; k++)
            {
                float a = (k + R() * 0.6f) / n * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0.9f + R() * 0.8f, Mathf.Sin(a)).normalized;
                float len = size * (0.75f + 0.4f * R());
                Color cb = tint * 0.6f; cb.a = 0.3f;
                Color ct = tint * (1f + 0.2f * R()); ct.a = 1f;
                // Laid nearly flat across: a frond faces the sky.
                cards.Add(Vector3.zero, d, Across(d, (R() - 0.5f) * 30f), len, len * 0.55f, FernFrond, cb, ct, 0.03f);
            }
            var empty = new Mesh { name = "Crown" };
            empty.SetVertices(new List<Vector3> { Vector3.zero, Vector3.zero, Vector3.zero });
            empty.SetTriangles(new[] { 0, 1, 2 }, 0);
            empty.normals = new[] { Vector3.up, Vector3.up, Vector3.up };
            empty.uv = new[] { new Vector2(1f, Plain), new Vector2(1f, Plain), new Vector2(1f, Plain) };
            return Join("Fern " + seed, empty, cards.ToMesh("Fronds"));
        }
    }
}
