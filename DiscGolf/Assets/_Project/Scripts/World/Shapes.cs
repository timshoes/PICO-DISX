using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>Seeded meshes for natural things: every seed gives a different tree or rock.</summary>
    public static class Shapes
    {
        /// <summary>A conifer: trunk and stacked, slightly drooping, uneven tiers. Colours baked in.</summary>
        public static Mesh Pine(int seed)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            float height = 8.5f + R() * 4f;
            Color bark = new Color(0.33f, 0.22f, 0.14f, 0.6f);
            Cone(verts, cols, tris, 0f, 0.32f + R() * 0.08f, 0.14f, height * 0.4f, 7, bark, bark, 0f, rnd);
            int tiers = 5 + rnd.Next(3);
            float hue = R() * 0.06f;
            for (int t = 0; t < tiers; t++)
            {
                float f = t / (float)(tiers - 1);
                float baseY = Mathf.Lerp(height * 0.2f, height - 2.2f, f);
                float r = Mathf.Lerp(2.6f, 0.8f, f) * (0.85f + 0.3f * R());
                float h = Mathf.Lerp(3.0f, 2.4f, f);
                float g = R() * 0.05f;
                Color low = new Color(0.07f + g + hue * 0.5f, 0.22f + g + hue, 0.10f, 0.4f);
                Color high = new Color(0.15f + g + hue * 0.5f, 0.36f + g + hue, 0.16f, 1f);
                Cone(verts, cols, tris, baseY, r, 0.06f, h, 10, low, high, 0.35f, rnd);
            }
            var mesh = new Mesh { name = "Pine " + seed };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            // Bend the normals upward so the canopy shades like foliage, not facets.
            var n = mesh.normals;
            for (int i = 0; i < n.Length; i++) n[i] = (n[i] + Vector3.up * 0.7f).normalized;
            mesh.normals = n;
            mesh.RecalculateBounds();
            return mesh;
        }

        static void Cone(List<Vector3> v, List<Color> c, List<int> t, float y0, float r0, float r1, float h, int sides, Color low, Color high, float jag, System.Random rnd)
        {
            int b = v.Count;
            float twist = (float)rnd.NextDouble() * Mathf.PI;
            for (int i = 0; i <= sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f + twist;
                // Uneven skirt: branches stick out by different amounts and droop.
                float k = i == sides ? 0f : (float)rnd.NextDouble();
                float rr = r0 * (1f + (k - 0.5f) * jag);
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(d * rr + Vector3.up * (y0 - 0.35f * k * jag)); c.Add(low);
                v.Add(d * r1 + Vector3.up * (y0 + h)); c.Add(high);
            }
            // Close the seam with the first ring position.
            v[b + sides * 2] = v[b]; v[b + sides * 2 + 1] = v[b + 1];
            for (int i = 0; i < sides; i++)
            {
                int a = b + i * 2;
                t.Add(a); t.Add(a + 1); t.Add(a + 2);
                t.Add(a + 1); t.Add(a + 3); t.Add(a + 2);
            }
        }

        static Mesh s_Sphere;

        /// <summary>A weathered granite boulder: a lumpy, flattened sphere with lighter tops.</summary>
        public static Mesh Boulder(int seed, Color granite)
        {
            var rnd = new System.Random(seed);
            if (s_Sphere == null) s_Sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var v = s_Sphere.vertices;
            var cols = new Color[v.Length];
            float ox = (float)rnd.NextDouble() * 50f, oz = (float)rnd.NextDouble() * 50f;
            Vector3 squash = new Vector3(1f + (float)rnd.NextDouble() * 0.5f, 0.6f + (float)rnd.NextDouble() * 0.3f, 1f);
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 d = v[i].normalized;
                float n = Mathf.PerlinNoise(d.x * 1.6f + ox, d.y * 1.6f + d.z * 1.3f + oz) * 0.7f + Mathf.PerlinNoise(d.x * 4f + oz, d.z * 4f + ox) * 0.3f;
                v[i] = Vector3.Scale(d * (0.5f + (n - 0.5f) * 0.5f), squash);
                float g = 0.85f + n * 0.25f;
                Color c = granite * g; c.a = Mathf.Clamp01(0.5f + d.y * 0.5f);
                cols[i] = c;
            }
            var m = new Mesh { name = "Boulder " + seed };
            m.vertices = v; m.triangles = s_Sphere.triangles; m.colors = cols;
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}
