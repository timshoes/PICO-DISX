using System.IO;
using UnityEditor;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Paints the foliage cards the trees and undergrowth are built from: a 2x2 atlas of sprays,
    /// drawn here stroke by stroke (no outside images, so nothing to license):
    ///   0 a fir spray: a stem with side twigs, every twig covered in short needles
    ///   1 a sequoia spray: drooping twigs of braided, scale-like cords
    ///   2 a leaf cluster: small oval leaves on radiating twigs (shrubs, oaks, manzanita)
    ///   3 a fern frond: a curved rachis with lobed pinnae
    /// RGB is brightness only (the generator's colours tint it), alpha is coverage. The branch base
    /// is at the bottom of each tile and its tip at the top, so a card is laid along its branch.
    /// </summary>
    public static class FoliageAtlas
    {
        const int Tile = 1024, Size = Tile * 2;
        public const string Path = "Assets/_Project/Landscape/FoliageCards.png";

        public static Texture2D Texture => AssetDatabase.LoadAssetAtPath<Texture2D>(Path);

        public static void EnsureBuilt() { if (!File.Exists(Path)) Build(); }

        static float[] _lum, _alpha;
        static System.Random _rnd;
        static float R() => (float)_rnd.NextDouble();
        static int _ox, _oy;   // the tile being painted, in pixels

        [MenuItem("DiscGolf/Rebuild foliage cards")]
        public static void Build()
        {
            _lum = new float[Size * Size]; _alpha = new float[Size * Size];
            _rnd = new System.Random(7);
            TileAt(0, 1); Fir();
            TileAt(1, 1); Sequoia();
            TileAt(0, 0); Leaves();
            TileAt(1, 0); Fern();
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false);
            var px = new Color32[Size * Size];
            for (int i = 0; i < px.Length; i++)
            {
                float l = Mathf.Clamp01(_lum[i]), a = Mathf.Clamp01(_alpha[i]);
                // A little warmth in the darker parts (older growth), cooler at the lit tips.
                px[i] = new Color32((byte)(255 * Mathf.Clamp01(l * 1.02f + (1f - l) * 0.03f)), (byte)(255 * l), (byte)(255 * Mathf.Clamp01(l * 0.97f)), (byte)(255 * a));
            }
            // Bleed colour into the empty pixels so filtering at the edges doesn't pull in black.
            Bleed(px);
            tex.SetPixels32(px);
            tex.Apply(false);
            File.WriteAllBytes(Path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(Path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = true;
            imp.mipMapsPreserveCoverage = true;
            imp.alphaTestReferenceValue = 0.5f;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Trilinear;
            imp.anisoLevel = 2;
            var android = imp.GetPlatformTextureSettings("Android");
            android.overridden = true; android.maxTextureSize = 2048; android.format = TextureImporterFormat.ASTC_6x6;
            imp.SetPlatformTextureSettings(android);
            imp.SaveAndReimport();
            _lum = null; _alpha = null;
            Debug.Log("[DISX] Foliage cards painted: " + Path);
        }

        static void TileAt(int tx, int ty) { _ox = tx * Tile; _oy = ty * Tile; }

        /// <summary>A tapered stroke from a to b (tile units 0..1), brightness l0 at a to l1 at b.</summary>
        static void Stroke(Vector2 a, Vector2 b, float r0, float r1, float l0, float l1)
        {
            float pad = Mathf.Max(r0, r1) + 2f / Tile;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - pad) * Tile)), x1 = Mathf.Min(Tile - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + pad) * Tile));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - pad) * Tile)), y1 = Mathf.Min(Tile - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + pad) * Tile));
            Vector2 ab = b - a; float len2 = Mathf.Max(ab.sqrMagnitude, 1e-9f);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2((x + 0.5f) / Tile, (y + 0.5f) / Tile);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                    float d = (p - (a + ab * t)).magnitude;
                    float r = Mathf.Lerp(r0, r1, t);
                    float cov = Mathf.Clamp01((r - d) * Tile + 0.5f);
                    if (cov <= 0f) continue;
                    // Rounded shading across the stroke: lit along its middle.
                    float across = Mathf.Clamp01(d / Mathf.Max(r, 1e-5f));
                    float l = Mathf.Lerp(l0, l1, t) * (1f - 0.28f * across * across);
                    int i = (_oy + y) * Size + _ox + x;
                    _lum[i] = Mathf.Lerp(_lum[i], l, cov);
                    _alpha[i] = Mathf.Max(_alpha[i], cov);
                }
        }

        static Vector2 Dir(float deg) => new Vector2(Mathf.Sin(deg * Mathf.Deg2Rad), Mathf.Cos(deg * Mathf.Deg2Rad));

        /// <summary>Points along a gently curving stem from base, heading deg, bending bend deg over its length.</summary>
        static Vector2[] Stem(Vector2 basePt, float heading, float bend, float length, int n)
        {
            var pts = new Vector2[n + 1]; pts[0] = basePt;
            for (int i = 1; i <= n; i++) pts[i] = pts[i - 1] + Dir(heading + bend * i / n) * (length / n);
            return pts;
        }

        static void DrawStem(Vector2[] s, float r0, float r1, float l)
        {
            for (int i = 0; i < s.Length - 1; i++)
                Stroke(s[i], s[i + 1], Mathf.Lerp(r0, r1, i / (float)(s.Length - 1)), Mathf.Lerp(r0, r1, (i + 1f) / (s.Length - 1)), l, l);
        }

        static Vector2 Along(Vector2[] s, float u, out Vector2 tangent)
        {
            float f = Mathf.Clamp01(u) * (s.Length - 1); int i = Mathf.Min(s.Length - 2, (int)f);
            tangent = (s[i + 1] - s[i]).normalized;
            return Vector2.Lerp(s[i], s[i + 1], f - i);
        }

        static float Angle(Vector2 d) => Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;

        static void Needles(Vector2[] twig, float density, float len, float spread, float lumBase)
        {
            int n = Mathf.RoundToInt(density);
            for (int k = 0; k < n; k++)
            {
                float u = (k + R()) / n;
                var p = Along(twig, u, out var tan);
                float h = Angle(tan);
                float taper = Mathf.Lerp(1f, 0.55f, u);
                foreach (float side in new[] { -1f, 1f })
                {
                    float a = h + side * (spread + (R() - 0.5f) * 18f);
                    float l = len * taper * (0.8f + 0.4f * R());
                    float lit = lumBase * (0.85f + 0.3f * R());
                    Stroke(p, p + Dir(a) * l, 0.0032f, 0.0012f, lit * 0.62f, Mathf.Min(1f, lit * 1.08f));
                }
            }
        }

        static void Fir()
        {
            // The far sprays first (darker, inside the branch), then the near ones.
            var stem = Stem(new Vector2(0.5f, 0.03f), (R() - 0.5f) * 6f, (R() - 0.5f) * 14f, 0.9f, 16);
            for (int pass = 0; pass < 2; pass++)
            {
                float lum = pass == 0 ? 0.55f : 0.9f;
                for (float u = 0.05f + pass * 0.025f; u < 0.94f; u += 0.05f)
                {
                    var p = Along(stem, u, out var tan);
                    float side = (Mathf.RoundToInt(u / 0.05f) + pass) % 2 == 0 ? 1f : -1f;
                    float len = Mathf.Lerp(0.34f, 0.10f, u) * (0.8f + 0.35f * R());
                    var twig = Stem(p, Angle(tan) + side * (48f + R() * 14f), -side * (10f + R() * 16f), len, 6);
                    DrawStem(twig, 0.0045f, 0.002f, lum * 0.5f);
                    Needles(twig, len * 420f, 0.032f, 56f, lum);
                }
            }
            DrawStem(stem, 0.010f, 0.003f, 0.38f);
            Needles(stem, 140, 0.04f, 50f, 0.85f);
        }

        static void Sequoia()
        {
            var stem = Stem(new Vector2(0.5f, 0.03f), (R() - 0.5f) * 8f, (R() - 0.5f) * 30f, 0.88f, 16);
            DrawStem(stem, 0.009f, 0.003f, 0.36f);
            for (float u = 0.05f; u < 0.95f; u += 0.045f)
            {
                var p = Along(stem, u, out var tan);
                float side = R() < 0.5f ? 1f : -1f;
                float len = Mathf.Lerp(0.30f, 0.12f, u) * (0.75f + 0.4f * R());
                // Twigs droop toward the tile's bottom (gravity on a branch held level).
                var twig = Stem(p, Angle(tan) + side * (55f + R() * 25f), side * (25f + R() * 25f), len, 8);
                float lum = 0.6f + 0.35f * R();
                for (int k = 0; k < twig.Length - 1; k++)
                {
                    // Braided cords: overlapping short fat scales along the twig, thickest mid-way.
                    Vector2 a = twig[k], b = twig[k + 1];
                    for (int s = 0; s < 4; s++)
                    {
                        Vector2 q = Vector2.Lerp(a, b, s / 4f), d = (b - a).normalized;
                        float w = 0.0065f * Mathf.Sin(Mathf.PI * (k + s / 4f) / twig.Length + 0.3f);
                        Stroke(q - d * 0.006f, q + d * 0.008f, w + 0.002f, w * 0.6f + 0.0015f, lum * 0.6f, lum);
                        if (R() < 0.35f)
                        {
                            Vector2 off = new Vector2(-d.y, d.x) * (R() < 0.5f ? 1f : -1f);
                            var sp = Stem(q, Angle(d + off * 0.9f), (R() - 0.5f) * 40f, 0.03f + 0.03f * R(), 3);
                            for (int m = 0; m < sp.Length - 1; m++) Stroke(sp[m], sp[m + 1], 0.0045f, 0.003f, lum * 0.55f, lum * 0.95f);
                        }
                    }
                }
            }
        }

        static void Leaves()
        {
            Vector2 root = new Vector2(0.5f, 0.04f);
            int twigs = 9;
            for (int k = 0; k < twigs; k++)
            {
                float heading = Mathf.Lerp(-55f, 55f, (k + R() * 0.6f) / twigs);
                var twig = Stem(root, heading, (R() - 0.5f) * 40f, 0.55f + 0.35f * R(), 8);
                DrawStem(twig, 0.0055f, 0.002f, 0.35f);
                for (float u = 0.25f; u < 1.0f; u += 0.07f)
                {
                    var p = Along(twig, u, out var tan);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        if (R() < 0.15f) continue;
                        float a = Angle(tan) + side * (35f + R() * 40f);
                        float len = 0.055f + 0.035f * R();
                        Vector2 d = Dir(a);
                        // Sun from above: the upper leaves brighter.
                        float lit = Mathf.Lerp(0.55f, 1f, p.y) * (0.8f + 0.3f * R());
                        Stroke(p, p + d * len * 0.15f, 0.002f, 0.002f, 0.4f, 0.4f);     // stalk
                        Stroke(p + d * len * 0.15f, p + d * len, len * 0.26f, len * 0.05f, lit * 0.8f, lit);
                        Stroke(p + d * len * 0.15f, p + d * len * 0.9f, 0.0016f, 0.0008f, lit * 1.1f, lit * 1.1f);   // midrib
                    }
                }
            }
        }

        static void Fern()
        {
            var rachis = Stem(new Vector2(0.5f, 0.02f), -8f, 34f, 0.94f, 20);
            for (float u = 0.08f; u < 0.97f; u += 0.035f)
            {
                var p = Along(rachis, u, out var tan);
                float len = Mathf.Sin(Mathf.PI * Mathf.Lerp(0.15f, 1f, u)) * 0.26f * (0.85f + 0.3f * R()) + 0.02f;
                foreach (float side in new[] { -1f, 1f })
                {
                    var pinna = Stem(p, Angle(tan) + side * (62f + R() * 10f), side * 12f, len, 6);
                    float lit = 0.65f + 0.35f * R();
                    DrawStem(pinna, 0.0022f, 0.001f, lit * 0.6f);
                    // Lobes along the pinna.
                    for (float w = 0.1f; w < 1f; w += 0.12f)
                    {
                        var q = Along(pinna, w, out var t2);
                        float ll = 0.022f * (1.1f - w);
                        foreach (float s2 in new[] { -1f, 1f })
                            Stroke(q, q + Dir(Angle(t2) + s2 * 50f) * ll, 0.0075f * (1.1f - w), 0.003f, lit * 0.75f, lit);
                    }
                }
            }
            DrawStem(rachis, 0.0045f, 0.0018f, 0.42f);
        }

        static void Bleed(Color32[] px)
        {
            // A few passes of copying the colour of covered neighbours into empty pixels.
            var src = (Color32[])px.Clone();
            for (int pass = 0; pass < 6; pass++)
            {
                for (int y = 1; y < Size - 1; y++)
                    for (int x = 1; x < Size - 1; x++)
                    {
                        int i = y * Size + x;
                        if (src[i].a > 8) continue;
                        int r = 0, g = 0, b = 0, n = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            int j = k == 0 ? i - 1 : k == 1 ? i + 1 : k == 2 ? i - Size : i + Size;
                            if (src[j].a > 8 || (src[j].r | src[j].g | src[j].b) != 0) { r += src[j].r; g += src[j].g; b += src[j].b; n++; }
                        }
                        if (n > 0) px[i] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), src[i].a);
                    }
                System.Array.Copy(px, src, px.Length);
            }
        }
    }
}
