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
            // Many shallow, ragged tiers read as branches rather than stacked cones; a narrow,
            // slightly blue-green crown like the conifers of the Sierra.
            int tiers = 8 + rnd.Next(4);
            float hue = R() * 0.05f, blue = R() * 0.04f;
            float widest = 2.1f + R() * 0.7f;
            for (int t = 0; t < tiers; t++)
            {
                float f = t / (float)(tiers - 1);
                float baseY = Mathf.Lerp(height * 0.22f, height - 1.6f, f);
                float r = Mathf.Lerp(widest, 0.45f, Mathf.Pow(f, 0.9f)) * (0.8f + 0.4f * R());
                float h = Mathf.Lerp(2.3f, 1.6f, f);
                float g = R() * 0.04f;
                Color low = new Color(0.05f + g + hue * 0.4f, 0.15f + g + hue, 0.08f + blue, 0.35f);
                Color high = new Color(0.12f + g + hue * 0.5f, 0.29f + g + hue, 0.14f + blue, 1f);
                Cone(verts, cols, tris, baseY, r, 0.05f, h, 13, low, high, 0.7f, rnd);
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

        /// <summary>
        /// A weathered sandstone arch standing across the local z axis (throw along z to go through).
        /// <paramref name="span"/> is the half-width of the opening; <paramref name="depth"/> stretches
        /// the rock front to back: 1 is a slender arch, 3 or more a short tunnel, a cave to throw through.
        /// </summary>
        public static Mesh Arch(int seed, float span, float depth, Color sandstone, bool ring = false)
        {
            var rnd = new System.Random(seed);
            const int along = 40, around = 14;
            float nseed = (float)rnd.NextDouble() * 100f;
            float lean = ((float)rnd.NextDouble() - 0.5f) * 0.3f;
            var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            for (int i = 0; i <= along; i++)
            {
                float u = i / (float)along;
                // An arch springs from the ground; a ring (a rock window) is a full loop standing on its base.
                float ang = ring ? -Mathf.PI * 0.5f + u * Mathf.PI * 2f : Mathf.Lerp(-0.2f, Mathf.PI + 0.2f, u);
                float sy = ring ? 1f : 1.2f;
                float lift = ring ? span + span * 0.35f : 0f;
                Vector3 c = new Vector3(Mathf.Cos(ang) * span, Mathf.Sin(ang) * span * sy + lift, Mathf.Sin(ang) * lean * span);
                Vector3 tangent = new Vector3(-Mathf.Sin(ang), Mathf.Cos(ang) * sy, Mathf.Cos(ang) * lean).normalized;
                Vector3 up = Vector3.Cross(Vector3.forward, tangent).normalized;
                Vector3 side = Vector3.Cross(tangent, up).normalized;
                // Thick at the feet (or at the base of a ring), thinner at the top.
                float thick = (ring ? Mathf.Lerp(2.0f, 4.2f, Mathf.Pow(Mathf.Max(0f, -Mathf.Sin(ang)), 2f)) : Mathf.Lerp(3.6f, 2.0f, Mathf.Sin(u * Mathf.PI))) * span / 8f;
                for (int j = 0; j <= around; j++)
                {
                    float a = j / (float)around * Mathf.PI * 2f;
                    Vector3 dir = up * Mathf.Cos(a) + side * Mathf.Sin(a) * 1.5f * depth;
                    Vector3 p = c + dir * thick;
                    float n = Mathf.PerlinNoise(p.x * 0.35f + nseed, p.y * 0.35f + p.z * 0.2f) * 0.6f + Mathf.PerlinNoise(p.x * 1.1f, p.y * 1.1f + p.z * 0.7f + nseed) * 0.4f;
                    p += dir.normalized * (n - 0.5f) * 1.8f * span / 8f;
                    verts.Add(p);
                    float band = Mathf.Sin(p.y * 2.1f + n * 4f) * 0.5f + 0.5f;
                    Color col = Color.Lerp(sandstone * 0.88f, sandstone * 1.15f + new Color(0.05f, 0.08f, 0.06f), band);
                    // Darker inside the opening and underneath.
                    col.a = Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(Vector3.Dot(dir.normalized, Vector3.up) * 0.5f + 0.5f));
                    cols.Add(col);
                }
            }
            for (int i = 0; i < along; i++)
                for (int j = 0; j < around; j++)
                {
                    int a = i * (around + 1) + j, b = a + 1, c = a + around + 1, d = c + 1;
                    tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c);
                }
            var mesh = new Mesh { name = depth > 2f ? "Tunnel " + seed : "Arch " + seed };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A giant sequoia: a huge fluted cinnamon-red trunk with a wide buttressed foot, bare for
        /// most of its height, and rounded clumps of foliage high up. About 45 to 60 m tall.
        /// </summary>
        public static Mesh Sequoia(int seed, out float trunkRadius)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            float height = 45f + R() * 15f;
            trunkRadius = 2.6f + R() * 0.9f;
            const int sides = 18, rings = 14;
            float ox = R() * 20f;
            for (int k = 0; k <= rings; k++)
            {
                float f = k / (float)rings;
                float y = Mathf.Pow(f, 1.2f) * height * 0.82f;
                // Buttressed foot, then a slow taper.
                float rr = trunkRadius * (Mathf.Lerp(1f, 0.32f, f) + 0.7f * Mathf.Pow(1f - Mathf.Clamp01(y / 4f), 2f));
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    // Deep vertical fluting of the bark.
                    float flute = 1f + 0.07f * Mathf.Sin(a * 9f + ox) + 0.04f * Mathf.Sin(a * 23f + ox * 2f);
                    v.Add(new Vector3(Mathf.Cos(a) * rr * flute, y, Mathf.Sin(a) * rr * flute));
                    float stripe = Mathf.PerlinNoise(a * 6f + ox, y * 0.08f);
                    Color bark = Color.Lerp(new Color(0.42f, 0.18f, 0.09f), new Color(0.66f, 0.33f, 0.17f), stripe);
                    bark.a = Mathf.Lerp(0.45f, 0.9f, Mathf.Clamp01(y / 6f)) * (0.85f + 0.15f * flute);
                    c.Add(bark);
                }
            }
            for (int k = 0; k < rings; k++)
                for (int s = 0; s < sides; s++)
                {
                    int a = k * (sides + 1) + s, b = a + 1, d = a + sides + 1, e = d + 1;
                    t.Add(a); t.Add(d); t.Add(b); t.Add(b); t.Add(d); t.Add(e);
                }
            // Foliage clumps in the top third, the crown narrowing to a rounded top.
            int clumps = 9 + rnd.Next(5);
            for (int i = 0; i < clumps; i++)
            {
                float f = Mathf.Lerp(0.55f, 0.98f, i / (float)(clumps - 1));
                float y = height * f;
                float reach = Mathf.Lerp(7f, 2.5f, f) * (0.8f + 0.4f * R());
                float a = R() * Mathf.PI * 2f;
                Vector3 centre = new Vector3(Mathf.Cos(a) * reach * 0.6f, y, Mathf.Sin(a) * reach * 0.6f);
                Blob(v, c, t, centre, new Vector3(reach, reach * 0.55f, reach), rnd,
                     new Color(0.10f, 0.24f, 0.10f, 0.45f), new Color(0.22f, 0.40f, 0.16f, 1f));
            }
            return NoStrata(Finish("Sequoia " + seed, v, c, t, 0.4f));
        }

        /// <summary>A saguaro cactus: a ribbed green column with two or three upturned arms.</summary>
        public static Mesh Saguaro(int seed)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            float height = 5f + R() * 6f, r = 0.32f + R() * 0.12f;
            Color low = new Color(0.22f, 0.36f, 0.18f, 0.6f), high = new Color(0.36f, 0.50f, 0.26f, 1f);
            Ribbed(v, c, t, Vector3.zero, Vector3.up, height, r, low, high);
            int arms = 1 + rnd.Next(3);
            for (int i = 0; i < arms; i++)
            {
                float a = R() * Mathf.PI * 2f, y = height * (0.4f + 0.25f * R());
                Vector3 side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float ra = r * 0.7f, outLen = 0.6f + R() * 0.5f;
                Ribbed(v, c, t, new Vector3(0f, y, 0f), side, outLen + r, ra, low, high);
                Ribbed(v, c, t, new Vector3(0f, y, 0f) + side * (outLen + r), Vector3.up, height * (0.3f + 0.25f * R()), ra, low, high);
            }
            return Finish("Saguaro " + seed, v, c, t, 0f);
        }

        /// <summary>A banded red sandstone hoodoo: a stack of weathered drums with a capstone.</summary>
        public static Mesh Hoodoo(int seed, Color sandstone)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            float height = 7f + R() * 12f, r = 1.4f + R() * 1.6f;
            const int sides = 12, rings = 16;
            float ox = R() * 30f;
            for (int k = 0; k <= rings; k++)
            {
                float f = k / (float)rings, y = f * height;
                // Pinched waists between harder bands, a wider cap at the top.
                float waist = 0.75f + 0.25f * Mathf.Sin(f * Mathf.PI * (3f + R() * 0.2f) + ox);
                float rr = r * Mathf.Lerp(1.25f, 0.7f, f) * waist * (f > 0.88f ? 1.35f : 1f);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    float n = Mathf.PerlinNoise(Mathf.Cos(a) * 1.5f + ox, y * 0.3f) * 0.35f;
                    v.Add(new Vector3(Mathf.Cos(a) * rr * (0.85f + n), y, Mathf.Sin(a) * rr * (0.85f + n)));
                    float band = Mathf.Sin(y * 2.3f + n * 6f) * 0.5f + 0.5f;
                    Color col = Color.Lerp(sandstone * 0.82f, sandstone * 1.18f + new Color(0.08f, 0.07f, 0.04f), band);
                    if (f > 0.88f) col = Color.Lerp(col, new Color(0.80f, 0.70f, 0.55f), 0.5f);
                    col.a = Mathf.Lerp(0.55f, 1f, f);
                    c.Add(col);
                }
            }
            for (int k = 0; k < rings; k++)
                for (int s = 0; s < sides; s++)
                {
                    int a = k * (sides + 1) + s, b = a + 1, d = a + sides + 1, e = d + 1;
                    t.Add(a); t.Add(d); t.Add(b); t.Add(b); t.Add(d); t.Add(e);
                }
            return Finish("Hoodoo " + seed, v, c, t, 0f);
        }

        /// <summary>
        /// A wooden footbridge along local z: planks, two side beams and simple rails, arched a
        /// little in the middle. <paramref name="length"/> and <paramref name="width"/> in metres.
        /// </summary>
        public static Mesh Bridge(float length, float width)
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            Color wood = new Color(0.46f, 0.32f, 0.19f, 0.9f), dark = new Color(0.30f, 0.20f, 0.12f, 0.6f);
            int planks = Mathf.Max(4, Mathf.RoundToInt(length / 0.32f));
            float Arch(float z) => 0.45f * Mathf.Sin(Mathf.Clamp01(z / length + 0.5f) * Mathf.PI);
            for (int i = 0; i < planks; i++)
            {
                float z0 = -length * 0.5f + i * length / planks, z1 = z0 + length / planks * 0.85f;
                float y = Arch((z0 + z1) * 0.5f);
                Box(v, c, t, new Vector3(0f, y, (z0 + z1) * 0.5f), new Vector3(width, 0.07f, z1 - z0), i % 3 == 0 ? wood * 0.9f : wood);
            }
            int posts = Mathf.Max(3, Mathf.RoundToInt(length / 1.6f));
            foreach (float sx in new[] { -1f, 1f })
            {
                float x = sx * width * 0.5f;
                for (int i = 0; i <= posts; i++)
                {
                    float z = -length * 0.5f + i * length / posts;
                    Box(v, c, t, new Vector3(x, Arch(z) + 0.45f, z), new Vector3(0.09f, 0.95f, 0.09f), dark);
                    if (i < posts)
                    {
                        float zm = z + length / posts * 0.5f;
                        Box(v, c, t, new Vector3(x, Arch(zm) + 0.9f, zm), new Vector3(0.07f, 0.07f, length / posts), wood);
                        Box(v, c, t, new Vector3(x, Arch(zm) - 0.08f, zm), new Vector3(0.14f, 0.18f, length / posts), dark);
                    }
                }
            }
            return NoStrata(Finish("Footbridge", v, c, t, 0f));
        }

        static void Box(List<Vector3> v, List<Color> c, List<int> t, Vector3 centre, Vector3 size, Color col)
        {
            Vector3 h = size * 0.5f;
            Vector3[] n = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var f in n)
            {
                Vector3 u = Mathf.Abs(f.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 w = Vector3.Cross(f, u);
                int b = v.Count;
                Vector3 fc = centre + Vector3.Scale(f, h);
                Vector3 uu = Vector3.Scale(u, h), ww = Vector3.Scale(w, h);
                v.Add(fc - uu - ww); v.Add(fc + uu - ww); v.Add(fc + uu + ww); v.Add(fc - uu + ww);
                Color shade = col; shade.a = col.a * (f.y < -0.5f ? 0.5f : 1f);
                for (int i = 0; i < 4; i++) c.Add(shade);
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }
        }

        static void Ribbed(List<Vector3> v, List<Color> c, List<int> t, Vector3 from, Vector3 dir, float len, float r, Color low, Color high)
        {
            const int sides = 12, rings = 6;
            dir.Normalize();
            Vector3 a1 = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized, a2 = Vector3.Cross(dir, a1);
            int b = v.Count;
            for (int k = 0; k <= rings; k++)
            {
                float f = k / (float)rings;
                float rr = r * (k == rings ? 0.55f : 1f);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    float rib = 1f + 0.12f * Mathf.Cos(a * 6f);
                    v.Add(from + dir * (len * f) + (a1 * Mathf.Cos(a) + a2 * Mathf.Sin(a)) * rr * rib);
                    c.Add(Color.Lerp(low, high, 0.3f + 0.7f * f) * (0.85f + 0.15f * rib));
                }
            }
            for (int k = 0; k < rings; k++)
                for (int s = 0; s < sides; s++)
                {
                    int a = b + k * (sides + 1) + s, bb = a + 1, d = a + sides + 1, e = d + 1;
                    t.Add(a); t.Add(d); t.Add(bb); t.Add(bb); t.Add(d); t.Add(e);
                }
        }

        static void Blob(List<Vector3> v, List<Color> c, List<int> t, Vector3 centre, Vector3 radii, System.Random rnd, Color low, Color high)
        {
            if (s_Sphere == null) s_Sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var sv = s_Sphere.vertices; var st = s_Sphere.triangles;
            float ox = (float)rnd.NextDouble() * 40f;
            int b = v.Count;
            foreach (var p in sv)
            {
                Vector3 d = p.normalized;
                float n = Mathf.PerlinNoise(d.x * 2.2f + ox, d.y * 2.2f + d.z * 1.7f) * 0.5f + 0.75f;
                v.Add(centre + Vector3.Scale(d, radii) * n);
                c.Add(Color.Lerp(low, high, Mathf.Clamp01(d.y * 0.6f + 0.5f)));
            }
            foreach (int i in st) t.Add(b + i);
        }

        static Mesh Finish(string name, List<Vector3> v, List<Color> c, List<int> t, float upBend)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            if (upBend > 0f)
            {
                var n = mesh.normals;
                for (int i = 0; i < n.Length; i++) n[i] = (n[i] + Vector3.up * upBend).normalized;
                mesh.normals = n;
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Marks a mesh as not layered rock (uv.x = 1), so the shader draws no strata on it.</summary>
        public static Mesh NoStrata(Mesh m)
        {
            var uv = new Vector2[m.vertexCount];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(1f, 0f);
            m.uv = uv;
            return m;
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
