using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>Seeded meshes for natural things: every seed gives a different tree or rock.</summary>
    public static partial class Shapes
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
                // The same greens as the branch-and-needle trees (ShapesFoliage.ConiferReal), seen from
                // afar: shaded inside, lit sprays at the tips, so a tree keeps its colour as it changes.
                float mix = Mathf.Clamp01(hue * 20f);
                Color baseTint = Color.Lerp(new Color(0.21f, 0.32f, 0.23f), new Color(0.27f, 0.33f, 0.17f), mix);
                Color tipTint = Color.Lerp(new Color(0.38f, 0.52f, 0.37f), new Color(0.46f, 0.54f, 0.27f), mix);
                Color low = baseTint * (0.5f + g * 3f); low.a = 0.35f;
                Color high = Color.Lerp(baseTint, tipTint, 0.55f + g * 4f) * 0.95f; high.a = 1f;
                low.b += blue * 0.5f; high.b += blue * 0.5f;
                // A dense inner cone, then drooping branch fans that break the outline, so the tree has
                // a ragged silhouette with gaps instead of reading as stacked skirts.
                Cone(verts, cols, tris, baseY + h * 0.15f, r * 0.62f, 0.05f, h * 0.9f, 9, low, high, 0.35f, rnd);
                int fans = 6 + rnd.Next(3);
                float spin = R() * 6.3f;
                for (int k = 0; k < fans; k++)
                {
                    float a = spin + (k + (R() - 0.5f) * 0.5f) / fans * Mathf.PI * 2f;
                    float len = r * (0.85f + 0.3f * R());
                    Branch(verts, cols, tris, baseY + h * (0.35f + 0.25f * R()), a, len, len * (0.3f + 0.15f * R()), low, high);
                }
            }
            var mesh = new Mesh { name = "Pine " + seed };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            // Bend the normals upward so the canopy shades like foliage, not facets.
            var n = mesh.normals;
            for (int i = 0; i < n.Length; i++) n[i] = (n[i] + Vector3.up * 0.7f).normalized;
            mesh.normals = n;
            // Wind: the crown sways, more toward the top; the trunk barely.
            var sway = new Vector2[verts.Count];
            for (int i = 0; i < sway.Length; i++) sway[i] = new Vector2(Mathf.Pow(Mathf.Clamp01(verts[i].y / height), 1.6f) * 0.22f, 0f);
            mesh.uv2 = sway;
            mesh.RecalculateBounds();
            return Tag(mesh, false, FoliageOrBark);
        }

        /// <summary>One drooping, two-sided branch fan from the trunk, tapering to a point.</summary>
        static void Branch(List<Vector3> v, List<Color> c, List<int> t, float y, float ang, float len, float droop, Color low, Color high)
        {
            Vector3 d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)), s = new Vector3(-d.z, 0f, d.x);
            int b = v.Count;
            v.Add(d * 0.12f + s * len * 0.16f + Vector3.up * y); c.Add(low);
            v.Add(d * 0.12f - s * len * 0.16f + Vector3.up * y); c.Add(low);
            v.Add(d * len * 0.55f + s * len * 0.30f + Vector3.up * (y - droop * 0.35f)); c.Add(Color.Lerp(low, high, 0.6f));
            v.Add(d * len * 0.55f - s * len * 0.30f + Vector3.up * (y - droop * 0.35f)); c.Add(Color.Lerp(low, high, 0.6f));
            v.Add(d * len + Vector3.up * (y - droop)); c.Add(high);
            int[] f = { 0, 2, 1, 1, 2, 3, 2, 4, 3 };
            for (int i = 0; i < f.Length; i += 3) { t.Add(b + f[i]); t.Add(b + f[i + 1]); t.Add(b + f[i + 2]); }
            for (int i = 0; i < f.Length; i += 3) { t.Add(b + f[i]); t.Add(b + f[i + 2]); t.Add(b + f[i + 1]); }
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
            const int along = 96, around = 30;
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
                    Vector3 dir = up * Mathf.Cos(a) + side * Mathf.Sin(a) * 1.9f * depth;
                    Vector3 p = c + dir * thick;
                    float n = Mathf.PerlinNoise(p.x * 0.35f + nseed, p.y * 0.35f + p.z * 0.2f) * 0.6f + Mathf.PerlinNoise(p.x * 1.1f, p.y * 1.1f + p.z * 0.7f + nseed) * 0.4f;
                    // Weathering: big lumps, then hard and soft layers that step the surface in and out.
                    float layer = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Mathf.PerlinNoise(p.y * 0.9f + nseed, 2.3f) - 0.4f) * 3f));
                    p += dir.normalized * ((n - 0.5f) * 2.6f + (layer - 0.5f) * 0.9f) * span / 8f;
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
            var mesh = FinishRock(depth > 2f ? "Tunnel " + seed : "Arch " + seed, verts, cols, tris, Stone.Sandstone, span * 0.9f, seed);
            return Tag(mesh, false, _ => Sandstone);
        }

        /// <summary>
        /// A giant sequoia: a huge fluted cinnamon-red trunk with a wide buttressed foot, bare for
        /// most of its height, and rounded clumps of foliage high up. About 45 to 60 m tall.
        /// </summary>
        public static Mesh Sequoia(int seed, out float trunkRadius) => Sequoia(seed, out trunkRadius, 0f, 0f);

        /// <summary>
        /// A giant sequoia. With a tunnel width above zero it is a drive-through tree: a tunnel that
        /// wide and that high runs through the foot of the trunk along local x, with flat bark walls
        /// and a roof, like the old carved trees of California.
        /// </summary>
        public static Mesh Sequoia(int seed, out float trunkRadius, float tunnelWidth, float tunnelHeight)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            float height = 72f + R() * 20f;   // giant sequoias: 70 to 90 m, the largest trees on Earth
            trunkRadius = 3.8f + R() * 1.2f;
            bool tunnel = tunnelWidth > 0f;
            int sides = tunnel ? 36 : 64;
            const int rings = 14;
            float ox = R() * 20f;
            // Ring heights: the usual taper; a tunnel tree first gets close rings up the tunnel.
            var ys = new List<float>();
            if (tunnel) for (int k = 0; k <= 5; k++) ys.Add(tunnelHeight * k / 5f);
            else foreach (float yb in new[] { 0f, 0.5f, 1.1f, 1.9f, 2.9f, 4.2f }) ys.Add(yb);   // close rings over the flared roots
            for (int k = 0; k <= rings; k++)
            {
                float yk = Mathf.Pow(k / (float)rings, 1.2f) * height * 0.82f;
                if (tunnel ? yk > tunnelHeight + 1.2f : yk > 5.4f) ys.Add(yk);
            }
            float hw = tunnelWidth * 0.5f;
            int tunnelRings = tunnel ? 6 : 0;   // rings 0 to 5 are cut by the tunnel
            int roots = 5 + rnd.Next(3); float rootPhase = R() * 6.3f;
            for (int k = 0; k < ys.Count; k++)
            {
                float y = ys[k];
                float f = y / (height * 0.82f);
                // Buttressed foot, then a slow taper.
                float rr = trunkRadius * (Mathf.Lerp(1f, 0.32f, f) + 0.7f * Mathf.Pow(1f - Mathf.Clamp01(y / 4f), 2f));
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    // Deep vertical furrows: sharp-bottomed grooves between rounded ridges, wandering a
                    // little up the trunk; and at the foot, flared roots that spread into the ground.
                    float wan = Mathf.Sin(y * 0.11f + ox) * 0.35f;
                    float groove = 1f - Mathf.Abs(Mathf.Sin((a + wan * 0.2f) * 9f + ox)), groove2 = 1f - Mathf.Abs(Mathf.Sin((a - wan * 0.1f) * 16f + ox * 2f));
                    float furrow = Mathf.Pow(groove, 3f) * 0.6f + Mathf.Pow(groove2, 4f) * 0.4f;
                    float flute = 1f - 0.15f * furrow + 0.02f * Mathf.Sin(a * 5f + ox);
                    if (!tunnel)
                    {
                        float lobe = Mathf.Pow(Mathf.Max(0f, Mathf.Cos((a - rootPhase) * roots * 0.5f)), 6f);
                        flute += lobe * 0.3f * Mathf.Exp(-y / 1.3f) * (0.8f + 0.4f * Mathf.PerlinNoise(a * 3f, ox));
                    }
                    var pv = new Vector3(Mathf.Cos(a) * rr * flute, y, Mathf.Sin(a) * rr * flute);
                    // In the tunnel the trunk splits in two: each point inside the tunnel moves out to
                    // its wall, so each half is closed by a flat face of bark.
                    if (k < tunnelRings) { float sg = s <= sides / 2 ? 1f : -1f; if (pv.z * sg < hw) pv.z = sg * hw; }
                    v.Add(pv);
                    float stripe = Mathf.PerlinNoise(a * 6f + ox, y * 0.08f);
                    Color bark = Color.Lerp(new Color(0.42f, 0.18f, 0.09f), new Color(0.66f, 0.33f, 0.17f), stripe);
                    bark *= 1f - 0.55f * furrow;   // furrows in shade and darker bark
                    bark.a = Mathf.Lerp(0.45f, 0.9f, Mathf.Clamp01(y / 6f)) * (1f - 0.35f * furrow);
                    c.Add(bark);
                }
            }
            for (int k = 0; k < ys.Count - 1; k++)
                for (int s = 0; s < sides; s++)
                {
                    if (k < tunnelRings - 1 && s == sides / 2) continue;   // the tunnel mouth
                    int a = k * (sides + 1) + s, b = a + 1, d = a + sides + 1, e = d + 1;
                    t.Add(a); t.Add(d); t.Add(b); t.Add(b); t.Add(d); t.Add(e);
                }
            if (tunnel)
            {
                int W(int k, int s) => k * (sides + 1) + s;
                void Both(int p, int q, int r) { t.Add(p); t.Add(q); t.Add(r); t.Add(p); t.Add(r); t.Add(q); }
                // The walls: each half's flat face from one mouth to the other, ring by ring.
                for (int k = 0; k < tunnelRings - 1; k++)
                {
                    Both(W(k, 0), W(k + 1, 0), W(k, sides / 2)); Both(W(k, sides / 2), W(k + 1, 0), W(k + 1, sides / 2));
                    Both(W(k, sides), W(k, sides / 2 + 1), W(k + 1, sides)); Both(W(k, sides / 2 + 1), W(k + 1, sides / 2 + 1), W(k + 1, sides));
                }
                // The roof, and the bark over the mouth on the +x side up to the first whole ring.
                int top = tunnelRings - 1;
                Both(W(top, 0), W(top, sides / 2), W(top, sides)); Both(W(top, sides / 2), W(top, sides / 2 + 1), W(top, sides));
                Both(W(top, sides), W(top + 1, sides), W(top, 0));
            }
            // The crown, as on a real giant sequoia: a bare trunk to half height, then thick, uneven
            // limbs that leave the trunk almost level and turn up at the ends, each carrying a few
            // flat-bottomed pads of foliage. Gaps between the limbs show sky, and the outline is ragged.
            int limbs = 16 + rnd.Next(8);
            float spin = R() * 6.3f;
            Color fLow = new Color(0.08f, 0.20f, 0.08f, 0.4f), fHigh = new Color(0.20f, 0.36f, 0.14f, 1f);
            Color limbCol = new Color(0.40f, 0.22f, 0.13f, 0.6f);
            var cards = new Cards
            {
                NormalAt = p => (p - new Vector3(0f, p.y - 4f, 0f)).normalized,
                SwayAt = p => 0f,   // trunk and limbs stand still; only the sprays move
            };
            Color sBase = new Color(0.16f, 0.25f, 0.13f), sTip = new Color(0.30f, 0.42f, 0.20f);
            for (int i = 0; i < limbs; i++)
            {
                float f = Mathf.Lerp(0.50f, 0.95f, Mathf.Pow(i / (float)(limbs - 1), 0.85f)) + (R() - 0.5f) * 0.04f;
                float y = height * f;
                float trunkR = trunkRadius * Mathf.Lerp(1f, 0.32f, Mathf.Clamp01(y / (height * 0.82f)));
                float reach = Mathf.Lerp(8.5f, 2.5f, (f - 0.5f) / 0.45f) * (0.65f + 0.6f * R()) * (height / 55f);
                float a = spin + i * 2.39996f + (R() - 0.5f) * 0.6f;   // golden angle: no two limbs line up
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 p0 = d * trunkR * 0.7f + Vector3.up * y;
                Vector3 p1 = d * (trunkR + reach * 0.6f) + Vector3.up * (y + reach * 0.15f);
                Vector3 p2 = d * (trunkR + reach) + Vector3.up * (y + reach * 0.45f);
                float lr = Mathf.Lerp(0.55f, 0.25f, (f - 0.5f) / 0.45f);
                Tube(v, c, t, p0, p1, lr, lr * 0.65f, limbCol);
                Tube(v, c, t, p1, p2, lr * 0.65f, lr * 0.3f, limbCol);
                int pads = 4 + rnd.Next(2);
                for (int k = 0; k < pads; k++)
                {
                    float u = Mathf.Lerp(0.3f, 1.08f, k / (float)Mathf.Max(1, pads - 1));
                    Vector3 at = Vector3.Lerp(p0, p2, u) + new Vector3(R() - 0.5f, 0.3f + R() * 0.5f, R() - 0.5f) * 1.2f;
                    float s = reach * (0.32f + 0.18f * R()) + 1.0f;
                    SprayCluster(cards, at, (d + Vector3.up * 0.35f).normalized, s * 1.5f, rnd, sBase, sTip);
                }
            }
            // A few dead stubs below the crown and a narrow rounded leader on top.
            for (int i = 0; i < 4; i++)
            {
                float y = height * (0.32f + R() * 0.16f);
                float trunkR = trunkRadius * Mathf.Lerp(1f, 0.32f, Mathf.Clamp01(y / (height * 0.82f)));
                float a = R() * 6.3f; Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Tube(v, c, t, d * trunkR * 0.7f + Vector3.up * y, d * (trunkR + 1.2f + R()) + Vector3.up * (y - 0.3f), 0.22f, 0.08f, limbCol);
            }
            for (int k = 0; k < 6; k++) SprayCluster(cards, new Vector3((R() - 0.5f) * 2f, height * (0.88f + 0.02f * k), (R() - 0.5f) * 2f), (Vector3.up + new Vector3(R() - 0.5f, 0f, R() - 0.5f)).normalized, 3.2f, rnd, sBase, sTip);
            return Join("Sequoia " + seed, Tag(Finish("Sequoia bark " + seed, v, c, t, 0f), true, _ => Bark), cards.ToMesh("Sequoia sprays"));
        }

        /// <summary>A tapered six-sided tube from a to b (limbs and branches).</summary>
        static void Tube(List<Vector3> v, List<Color> c, List<int> t, Vector3 a, Vector3 b, float ra, float rb, Color col)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 x = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized, z = Vector3.Cross(x, axis);
            int b0 = v.Count; const int n = 6;
            for (int end = 0; end < 2; end++)
                for (int s = 0; s <= n; s++)
                {
                    float ang = s / (float)n * Mathf.PI * 2f;
                    v.Add((end == 0 ? a : b) + (x * Mathf.Cos(ang) + z * Mathf.Sin(ang)) * (end == 0 ? ra : rb));
                    c.Add(col);
                }
            for (int s = 0; s < n; s++) { int p = b0 + s, q = p + n + 1; t.Add(p); t.Add(q); t.Add(p + 1); t.Add(p + 1); t.Add(q); t.Add(q + 1); }
        }

        /// <summary>
        /// A pad of foliage: a low-poly lumpy dome, flatter underneath, with deep noise so it reads as
        /// tufts rather than a ball. Cheaper than the built-in sphere (54 vertices).
        /// </summary>
        static void Puff(List<Vector3> v, List<Color> c, List<int> t, Vector3 centre, Vector3 radii, float yaw, System.Random rnd, Color low, Color high)
        {
            const int seg = 8, rings = 5;
            float ox = (float)rnd.NextDouble() * 40f;
            var rot = Quaternion.Euler(0f, -yaw * Mathf.Rad2Deg, 0f);
            int b = v.Count;
            for (int r = 0; r <= rings; r++)
            {
                float phi = r / (float)rings * Mathf.PI;          // 0 top, pi bottom
                for (int s = 0; s <= seg; s++)
                {
                    float th = s / (float)seg * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    float n = 0.62f + Mathf.PerlinNoise(d.x * 2.6f + ox, d.z * 2.6f + d.y * 1.9f) * 0.75f;
                    if (d.y < 0f) d.y *= 0.45f;                  // flat-bottomed
                    v.Add(centre + rot * Vector3.Scale(d, radii) * n);
                    c.Add(Color.Lerp(low, high, Mathf.Clamp01(d.y * 0.7f + 0.45f) * (0.75f + 0.25f * n)));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < seg; s++)
                {
                    int p = b + r * (seg + 1) + s, q = p + seg + 1;
                    t.Add(p); t.Add(p + 1); t.Add(q); t.Add(p + 1); t.Add(q + 1); t.Add(q);
                }
        }

        /// <summary>A saguaro cactus: a ribbed green column with two or three upturned arms.</summary>
        public static Mesh Saguaro(int seed)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            float height = 5f + R() * 6f, r = 0.32f + R() * 0.12f;
            Color low = new Color(0.25f, 0.33f, 0.20f, 0.6f), high = new Color(0.42f, 0.50f, 0.32f, 1f);
            Ribbed(v, c, t, Vector3.zero, Vector3.up, height, r, low, high);
            int arms = 1 + rnd.Next(3);
            for (int i = 0; i < arms; i++)
            {
                float a = R() * Mathf.PI * 2f, y = height * (0.4f + 0.25f * R());
                Vector3 side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float ra = r * 0.7f, outLen = 0.6f + R() * 0.5f;
                // Out and slightly up, a rounded elbow, then up: an arm grows, it is not bolted on.
                Vector3 p0 = new Vector3(0f, y, 0f), d0 = (side + Vector3.up * 0.25f).normalized;
                Vector3 p1 = p0 + d0 * (outLen + r * 0.6f);
                Ribbed(v, c, t, p0, d0, outLen + r * 0.6f, ra, low, high, false);
                Vector3 d1 = (side + Vector3.up * 1.2f).normalized;
                Ribbed(v, c, t, p1 - d0 * ra * 0.3f, d1, ra * 1.6f, ra, low, high, false);
                Vector3 p2 = p1 - d0 * ra * 0.3f + d1 * ra * 1.6f;
                Ribbed(v, c, t, p2 - d1 * ra * 0.3f, Vector3.up, height * (0.3f + 0.25f * R()), ra, low, high);
            }
            return Tag(Finish("Saguaro " + seed, v, c, t, 0f), false, _ => Plain);
        }

        /// <summary>
        /// A red sandstone hoodoo, as in Bryce: a column of many thin hard and soft layers, so the
        /// outline steps in and out unevenly; it wanders off the vertical, is lumpy in plan, flares
        /// into a scree skirt at the foot and carries a flat, overhanging caprock of harder, paler stone.
        /// </summary>
        public static Mesh Hoodoo(int seed, Color sandstone)
        {
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            float height = 7f + R() * 12f, r = 1.3f + R() * 1.5f;
            const int sides = 40, rings = 64;
            float ox = R() * 30f, oz = R() * 30f, ph1 = R() * 6.3f, ph2 = R() * 6.3f;
            float lobe2 = 0.10f + R() * 0.14f, lobe3 = 0.05f + R() * 0.10f;
            float capFrom = 0.91f + R() * 0.04f, capWide = 0.72f + R() * 0.3f;
            Color cap = Color.Lerp(sandstone, new Color(0.78f, 0.70f, 0.58f), 0.55f);
            // Vertical joints: two to four cracks cut into the column, deep in places and gone in others,
            // so the outline is broken rather than turned.
            int cracks = 2 + rnd.Next(3);
            var crackAt = new float[cracks]; var crackDeep = new float[cracks]; var crackSeed = new float[cracks];
            for (int i = 0; i < cracks; i++) { crackAt[i] = R() * 6.283f; crackDeep[i] = 0.12f + R() * 0.16f; crackSeed[i] = R() * 50f; }
            for (int k = 0; k <= rings; k++)
            {
                float f = k / (float)rings, y = f * height;
                // Hard layers stand out, soft ones are cut back: a stepped, uneven profile.
                float hard = Mathf.PerlinNoise(y * 0.41f + ox, 1.7f) * 0.55f + Mathf.PerlinNoise(y * 1.3f + oz, 4.2f) * 0.3f + Mathf.PerlinNoise(y * 3.1f + ox, 7.7f) * 0.15f;
                float step = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((hard - 0.38f) * 3.2f));
                float profile = Mathf.Lerp(0.76f, 1.0f, step);
                float taper = Mathf.Lerp(1.05f, 0.72f, Mathf.Pow(f, 0.8f));
                float skirt = 1f + 0.55f * Mathf.Exp(-y / 1.6f);
                bool isCap = f >= capFrom;
                float rr = isCap ? r * capWide * (k == rings ? 0.92f : 1f) : r * profile * taper * skirt;
                // The axis wanders, so no two hoodoos stand quite straight.
                Vector3 axis = new Vector3((Mathf.PerlinNoise(y * 0.07f + ox, 9f) - 0.5f) * 1.6f, y, (Mathf.PerlinNoise(y * 0.07f + oz, 3f) - 0.5f) * 1.6f);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    float plan = 1f + lobe2 * Mathf.Sin(2f * a + ph1) + lobe3 * Mathf.Sin(3f * a + ph2)
                               + (Mathf.PerlinNoise(Mathf.Cos(a) * 1.3f + ox + y * 0.15f, Mathf.Sin(a) * 1.3f + y * 0.4f) - 0.5f) * 0.32f;
                    for (int ci = 0; ci < cracks; ci++)
                    {
                        float da = Mathf.DeltaAngle(a * Mathf.Rad2Deg, crackAt[ci] * Mathf.Rad2Deg) / 11f;
                        float along = Mathf.Clamp01((Mathf.PerlinNoise(y * 0.25f + crackSeed[ci], 0.5f) - 0.3f) * 2.5f);
                        plan -= crackDeep[ci] * along * Mathf.Exp(-da * da);
                    }
                    // Broken edges: the hard layers chip unevenly.
                    plan += (Mathf.PerlinNoise(a * 2.2f + ox, y * 1.7f) - 0.5f) * 0.14f * step;
                    if (isCap) plan = 1f + (plan - 1f) * 0.5f;
                    v.Add(axis + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rr * plan);
                    // Hard bands paler and pinker, soft ones a deeper orange; the foot in shade.
                    Color col = Color.Lerp(sandstone * 0.80f, sandstone * 1.12f + new Color(0.07f, 0.05f, 0.04f), step);
                    if (isCap) col = cap * (0.92f + 0.12f * hard);
                    col.a = Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(y / 2.5f)) * Mathf.Lerp(0.78f, 1f, step);
                    c.Add(col);
                }
            }
            for (int k = 0; k < rings; k++)
                for (int s = 0; s < sides; s++)
                {
                    int a = k * (sides + 1) + s, b = a + 1, d = a + sides + 1, e = d + 1;
                    t.Add(a); t.Add(d); t.Add(b); t.Add(b); t.Add(d); t.Add(e);
                }
            // Close the caprock with a flat top.
            int top = rings * (sides + 1), centre = v.Count;
            Vector3 mid = Vector3.zero; for (int s = 0; s < sides; s++) mid += v[top + s]; mid /= sides;
            v.Add(mid + Vector3.up * 0.05f); c.Add(cap);
            for (int s = 0; s < sides; s++) { t.Add(centre); t.Add(top + s + 1); t.Add(top + s); }
            return Tag(FinishRock("Hoodoo " + seed, v, c, t, Stone.Sandstone, r * 1.3f, seed, 0.7f), false, _ => Sandstone);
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
            return Tag(Finish("Footbridge", v, c, t, 0f), true, _ => Plain);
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

        static void Ribbed(List<Vector3> v, List<Color> c, List<int> t, Vector3 from, Vector3 dir, float len, float r, Color low, Color high, bool dome = true)
        {
            const int sides = 24, rings = 10;
            dir.Normalize();
            Vector3 a1 = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized, a2 = Vector3.Cross(dir, a1);
            int b = v.Count;
            for (int k = 0; k <= rings; k++)
            {
                float f = k / (float)rings;
                // A rounded crown at the top: the last part of the column closes like a dome.
                float yk = k < rings - 3 ? (len - r) * k / (rings - 3) : (len - r) + r * (k - (rings - 3)) / 3f;
                float top = dome ? Mathf.Clamp01((yk - (len - r)) / r) : 0f;
                if (!dome) yk = len * f;
                float rr = r * Mathf.Sqrt(Mathf.Max(0.02f, 1f - top * top)) * (1f + 0.04f * Mathf.Sin(f * 9f));
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    // Twelve deep pleats: sharp ridges, rounded grooves in shade.
                    float cr = Mathf.Abs(Mathf.Cos(a * 6f));
                    float rib = 0.84f + 0.2f * Mathf.Pow(cr, 3f);
                    v.Add(from + dir * yk + (a1 * Mathf.Cos(a) + a2 * Mathf.Sin(a)) * rr * rib);
                    c.Add(Color.Lerp(low, high, 0.35f + 0.65f * f) * (0.6f + 0.45f * Mathf.Pow(cr, 2f)));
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

        // Scanned surface layers, as the landscape shader reads them from uv.y (layer + 1; 0 means
        // "read it from the colour", Plain means no scanned surface). Order: see SurfaceAtlas.cs.
        public const int Meadow = 1, Lawn = 2, DesertDirt = 3, ForestFloor = 4, Granite = 5, Sandstone = 6, MossyRock = 7, Bark = 8, Foliage = 9, Plain = 10;

        static int FoliageOrBark(Color c) => c.g > Mathf.Max(c.r, c.b) * 1.04f ? Foliage : Bark;

        /// <summary>Says what each vertex is made of: uv.x 1 = no sandstone strata, uv.y the surface layer.</summary>
        public static Mesh Tag(Mesh m, bool noStrata, System.Func<Color, int> surface)
        {
            var cols = m.colors;
            var uv = new Vector2[m.vertexCount];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(noStrata ? 1f : 0f, i < cols.Length ? surface(cols[i]) : 0);
            m.uv = uv;
            return m;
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

        /// <summary>
        /// A boulder: a lumpy, flattened form broken by the rock generator into flat faces and
        /// edges. Granite by default; a red-led colour makes it sandstone. <paramref name="levels"/>
        /// sets how fine it is (3 for the usual rocks, 4 for big ones seen close).
        /// </summary>
        public static Mesh Boulder(int seed, Color granite, int levels = 3)
        {
            var rnd = new System.Random(seed);
            var v = new List<Vector3>(); var t = new List<int>();
            IcoSphere(Mathf.Clamp(levels, 2, 4), v, t);
            var c = new List<Color>(v.Count);
            float ox = (float)rnd.NextDouble() * 50f, oz = (float)rnd.NextDouble() * 50f;
            Vector3 squash = new Vector3(1f + (float)rnd.NextDouble() * 0.5f, 0.6f + (float)rnd.NextDouble() * 0.3f, 1f);
            bool sand = granite.r > granite.b * 1.4f;
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 d = v[i];
                float n = Mathf.PerlinNoise(d.x * 1.6f + ox, d.y * 1.6f + d.z * 1.3f + oz) * 0.7f + Mathf.PerlinNoise(d.x * 4f + oz, d.z * 4f + ox) * 0.3f;
                // A flatter underside, sitting into the ground.
                Vector3 p = d * (0.5f + (n - 0.5f) * 0.45f);
                if (p.y < -0.25f) p.y = -0.25f + (p.y + 0.25f) * 0.3f;
                v[i] = Vector3.Scale(p, squash);
                Color col = granite * (0.85f + n * 0.25f); col.a = Mathf.Clamp01(0.5f + d.y * 0.5f);
                c.Add(col);
            }
            var m = FinishRock("Boulder " + seed, v, c, t, sand ? Stone.Sandstone : Stone.Granite, 1f, seed);
            return Tag(m, false, col => col.g > Mathf.Max(col.r, col.b) * 1.04f ? MossyRock : sand ? Sandstone : Granite);
        }
    }
}
