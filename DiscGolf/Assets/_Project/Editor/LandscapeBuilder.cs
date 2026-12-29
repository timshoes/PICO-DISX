using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Builds the first stretch of the valley in code: a granite-walled valley floor with meadows and
    /// a river (Yosemite), red sandstone mesas and a natural arch (Death Valley), pine forest and
    /// boulders. Course-local: the tee is at the origin and play runs toward +z. Everything is
    /// placeholder-quality geometry built to be replaced by art assets, but lit and shaded to read as
    /// a real place.
    /// </summary>
    public static class LandscapeBuilder
    {
        const string Dir = "Assets/_Project/Landscape";
        public const float MinX = -560f, MaxX = 560f, MinZ = -320f, MaxZ = 880f, Cell = 6f;
        const int ChunkCells = 48;

        public static Material LandscapeMat, FoliageMat, WaterMat, SkyMat, WaterfallMat, RainbowMat, MistMat, LightShaftMat, CritterMat, GrassFieldMat;
        public static Texture2D Noise;

        // ------------------------------------------------------------------ shape of the land

        static float Fbm(float x, float z, int octaves = 4)
        {
            float a = 0.5f, f = 1f, s = 0f, n = 0f;
            for (int i = 0; i < octaves; i++) { s += a * Mathf.PerlinNoise(x * f + 17.3f * i, z * f - 9.1f * i); n += a; a *= 0.5f; f *= 2.03f; }
            return s / n;
        }

        public static float RiverX(float z) => 58f + 14f * Mathf.Sin(z / 47f) + 6f * Mathf.Sin(z / 19f + 1.3f);

        /// <summary>How much of the play lane (around the tee and the first holes) is kept flat, 0..1.</summary>
        static float Lane(float x, float z)
        {
            float lx = 1f - Mathf.InverseLerp(26f, 48f, Mathf.Abs(x));
            float lz = Mathf.InverseLerp(-40f, -18f, z) * (1f - Mathf.InverseLerp(85f, 120f, z));
            return Mathf.Clamp01(lx) * Mathf.Clamp01(lz);
        }

        static float Cliff(float d, float n)
        {
            if (d <= 0f) return 0f;
            float talus = Smooth(0f, 45f, d) * (22f + 18f * n);
            float wall = Smooth(30f, 75f, d) * (260f + 260f * n);
            return talus + wall + Mathf.Max(0f, d - 75f) * 0.6f;
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>Red sandstone mesas on the near left: 0..1 where the rock stands.</summary>
        static float Mesa(float x, float z)
        {
            if (x > -55f || x < -150f || z < -10f || z > 260f) return 0f;
            float n = Fbm(x * 0.018f + 40f, z * 0.018f, 3);
            float edge = Smooth(0.52f, 0.60f, n);
            float fadeX = Smooth(-55f, -75f, x);
            return edge * fadeX;
        }

        public static float Height(float x, float z)
        {
            float h = (Fbm(x * 0.008f, z * 0.008f) - 0.5f) * 7f + (Fbm(x * 0.035f, z * 0.035f) - 0.5f) * 1.6f;
            h *= 1f - Lane(x, z);
            // Granite valley walls left and right, a dome closing the far end, a rise behind the tee.
            float nl = Fbm(z * 0.006f, 3.3f, 3), nr = Fbm(z * 0.006f, 8.1f, 3);
            h += Cliff(-x - (230f + nl * 70f), Fbm(x * 0.01f, z * 0.01f + 50f, 2));
            h += Cliff(x - (255f + nr * 70f), Fbm(x * 0.01f + 30f, z * 0.01f, 2));
            float nf = Fbm(x * 0.007f + 12f, 5.5f, 3);
            h += Cliff(z - (620f + nf * 90f), Fbm(x * 0.012f, z * 0.012f + 9f, 2)) * 0.9f;
            h += Smooth(-150f, -260f, z) * 40f;
            // Mesas with flat tops and steep sides.
            float m = Mesa(x, z);
            h += m * (16f + 10f * Fbm(x * 0.05f, z * 0.05f, 2));
            // The river: a trench with gentle banks.
            float dr = Mathf.Abs(x - RiverX(z));
            h -= 2.1f * (1f - Smooth(5f, 12f, dr)) * (1f - Lane(x, z));
            return h;
        }

        static Vector3 Normal(float x, float z)
        {
            const float e = 1.5f;
            float hx = Height(x + e, z) - Height(x - e, z);
            float hz = Height(x, z + e) - Height(x, z - e);
            return new Vector3(-hx, 2f * e, -hz).normalized;
        }

        static Color GroundColor(float x, float z, float h, Vector3 n, float ao)
        {
            float slope = 1f - n.y;
            float v = Fbm(x * 0.03f + 7f, z * 0.03f, 3);
            float v2 = Fbm(x * 0.12f, z * 0.12f + 3f, 2);
            Color grassA = new Color(0.25f, 0.47f, 0.16f), grassB = new Color(0.47f, 0.58f, 0.21f), meadow = new Color(0.60f, 0.62f, 0.26f);
            Color c = Color.Lerp(grassA, grassB, v);
            c = Color.Lerp(c, meadow, Smooth(0.62f, 0.78f, v2) * 0.6f);
            // Lush and darker near the river, sandy right at the banks.
            float dr = Mathf.Abs(x - RiverX(z));
            c = Color.Lerp(c, new Color(0.18f, 0.40f, 0.15f), (1f - Smooth(8f, 30f, dr)) * 0.6f);
            c = Color.Lerp(c, new Color(0.58f, 0.53f, 0.42f), 1f - Smooth(6f, 11f, dr));
            // Granite on the steep and high ground, with warm streaks.
            Color granite = Color.Lerp(new Color(0.58f, 0.57f, 0.53f), new Color(0.72f, 0.64f, 0.50f), Fbm(x * 0.02f, h * 0.05f + z * 0.004f, 3));
            float rock = Smooth(0.22f, 0.42f, slope) + Smooth(60f, 120f, h) * 0.6f;
            c = Color.Lerp(c, granite, Mathf.Clamp01(rock));
            // Red sandstone mesas, banded by height.
            float m = Mesa(x, z);
            if (m > 0.01f)
            {
                float band = Mathf.Sin(h * 1.7f + v * 3f) * 0.5f + 0.5f;
                Color red = Color.Lerp(new Color(0.66f, 0.34f, 0.19f), new Color(0.80f, 0.50f, 0.30f), band);
                c = Color.Lerp(c, red, Mathf.Clamp01(m * (0.5f + slope * 2f)));
            }
            c.a = ao;
            return c;
        }

        // ------------------------------------------------------------------ assets

        static float Lattice(int x, int y, int p, int o)
        {
            x = ((x % p) + p) % p; y = ((y % p) + p) % p;
            uint h = (uint)(x * 374761393 + y * 668265263 + o * 2147483647 + 1013904223);
            h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }

        static float PeriodicNoise(float x, float y, int p, int o)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f); fy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
            float a = Lattice(x0, y0, p, o), b = Lattice(x0 + 1, y0, p, o), c = Lattice(x0, y0 + 1, p, o), d = Lattice(x0 + 1, y0 + 1, p, o);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        public static void EnsureAssets()
        {
            Directory.CreateDirectory(Dir);
            string noisePath = Dir + "/Noise.png";
            // Version 2 of the noise (see PeriodicNoise); the marker file makes old copies regenerate.
            string noiseMark = Dir + "/Noise.v2";
            if (!File.Exists(noisePath) || !File.Exists(noiseMark))
            {
                const int N = 256;
                var tex = new Texture2D(N, N, TextureFormat.RGB24, false);
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        // Tileable gradient-free value noise on a wrapped lattice: no mirror
                        // symmetry, no rows (the old four-corner blend made a kaleidoscope whose
                        // repeat showed as stripes across the meadows).
                        float s = 0f, amp = 0.5f, norm = 0f;
                        for (int o = 0; o < 6; o++)
                        {
                            int f = 4 << o;
                            s += PeriodicNoise(x * f / (float)N, y * f / (float)N, f, o) * amp; norm += amp; amp *= 0.55f;
                        }
                        float g = s / norm;
                        tex.SetPixel(x, y, new Color(g, g, g));
                    }
                File.WriteAllBytes(noisePath, tex.EncodeToPNG());
                File.WriteAllText(noiseMark, "periodic value noise\n");
                AssetDatabase.ImportAsset(noisePath);
                var imp = (TextureImporter)AssetImporter.GetAtPath(noisePath);
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.sRGBTexture = false;
                imp.mipmapEnabled = true;
                imp.SaveAndReimport();
            }
            Noise = AssetDatabase.LoadAssetAtPath<Texture2D>(noisePath);

            LandscapeMat = MakeMat("Landscape", "DiscGolf/Landscape");
            LandscapeMat.SetTexture("_DetailTex", Noise);
            SurfaceAtlas.EnsureBuilt();
            if (SurfaceAtlas.Grain != null && SurfaceAtlas.Bumps != null)
            {
                LandscapeMat.SetTexture("_Grain", SurfaceAtlas.Grain);
                LandscapeMat.SetTexture("_Bumps", SurfaceAtlas.Bumps);
                LandscapeMat.EnableKeyword("_SURFACES");
            }
            else LandscapeMat.DisableKeyword("_SURFACES");
            foreach (var hm in new[] { LandscapeMat }) { hm.SetColor("_HazeColor", new Color(0.70f, 0.80f, 0.92f, 0.72f)); hm.SetFloat("_HazeDistance", 1100f); }
            FoliageAtlas.EnsureBuilt();
            FoliageMat = MakeMat("Foliage", "DiscGolf/Foliage");
            FoliageMat.SetTexture("_MainTex", FoliageAtlas.Texture);
            FoliageMat.SetColor("_HazeColor", new Color(0.70f, 0.80f, 0.92f, 0.6f));
            FoliageMat.SetFloat("_HazeDistance", 2200f);
            FoliageMat.SetFloat("_ColourDepth", 1.5f);
            FoliageMat.SetFloat("_Cutoff", 0.5f);
            FoliageMat.SetFloat("_Translucency", 0.8f);
            EditorUtility.SetDirty(FoliageMat);
            FoliageMat.enableInstancing = true;
            WaterMat = MakeMat("Water", "DiscGolf/Water");
            WaterMat.SetTexture("_RippleTex", Noise);
            WaterMat.SetColor("_HazeColor", new Color(0.70f, 0.80f, 0.92f, 0.6f));
            WaterMat.SetFloat("_HazeDistance", 2200f);
            SkyMat = MakeMat("SkyDome", "DiscGolf/SkyDome");
            SkyMat.SetTexture("_CloudTex", Noise);
            WaterfallMat = MakeMat("Waterfall", "DiscGolf/Waterfall");
            WaterfallMat.SetTexture("_NoiseTex", Noise);
            RainbowMat = MakeMat("Rainbow", "DiscGolf/Rainbow");
            MistMat = MakeMat("Mist", "DiscGolf/Mist");
            CritterMat = MakeMat("Critter", "DiscGolf/Critter");
            GrassFieldMat = MakeMat("GrassField", "DiscGolf/GrassField");
            LightShaftMat = MakeMat("LightShaft", "DiscGolf/LightShaft");
            LightShaftMat.SetColor("_Color", new Color(1f, 0.94f, 0.82f));   // near-white sunlight, only a little warm
            LightShaftMat.SetFloat("_Strength", 0.14f);
        }

        static Material MakeMat(string name, string shader)
        {
            string path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader);
            if (sh == null) Debug.LogError("[DISX] Missing shader " + shader);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = $"{Dir}/{name}.asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // ------------------------------------------------------------------ build

        /// <summary>Builds the valley under <paramref name="course"/>; returns its root.</summary>
        public static Transform Build(Transform course, out List<Transform> obstacleTrees)
        {
            EnsureAssets();
            var root = new GameObject("Landscape").transform;
            root.SetParent(course, false);

            BuildTerrain(root);
            BuildWater(root);
            BuildArch(root, new Vector3(-30f, 0f, 58f), 18f);
            BuildForest(root);
            BuildBoulders(root);
            obstacleTrees = new List<Transform>();
            return root;
        }

        static void BuildTerrain(Transform root)
        {
            var parent = new GameObject("Ground").transform;
            parent.SetParent(root, false);
            int nx = Mathf.CeilToInt((MaxX - MinX) / Cell), nz = Mathf.CeilToInt((MaxZ - MinZ) / Cell);
            int idx = 0;
            for (int cz = 0; cz < nz; cz += ChunkCells)
                for (int cx = 0; cx < nx; cx += ChunkCells)
                {
                    int w = Mathf.Min(ChunkCells, nx - cx), d = Mathf.Min(ChunkCells, nz - cz);
                    var verts = new Vector3[(w + 1) * (d + 1)];
                    var norms = new Vector3[verts.Length];
                    var cols = new Color[verts.Length];
                    var tris = new int[w * d * 6];
                    for (int j = 0; j <= d; j++)
                        for (int i = 0; i <= w; i++)
                        {
                            float x = MinX + (cx + i) * Cell, z = MinZ + (cz + j) * Cell;
                            float h = Height(x, z);
                            var n = Normal(x, z);
                            // Occlusion from curvature: hollows and cliff feet are darker.
                            float around = (Height(x + 8f, z) + Height(x - 8f, z) + Height(x, z + 8f) + Height(x, z - 8f)) * 0.25f;
                            float ao = Mathf.Clamp01(1f - Mathf.Max(0f, around - h) * 0.06f);
                            int k = j * (w + 1) + i;
                            verts[k] = new Vector3(x, h, z);
                            norms[k] = n;
                            cols[k] = GroundColor(x, z, h, n, ao);
                        }
                    int t = 0;
                    for (int j = 0; j < d; j++)
                        for (int i = 0; i < w; i++)
                        {
                            int a = j * (w + 1) + i, b = a + 1, c = a + (w + 1), e = c + 1;
                            tris[t++] = a; tris[t++] = c; tris[t++] = b;
                            tris[t++] = b; tris[t++] = c; tris[t++] = e;
                        }
                    var mesh = new Mesh { name = $"Ground {idx}" };
                    mesh.indexFormat = IndexFormat.UInt16;
                    mesh.vertices = verts; mesh.normals = norms; mesh.colors = cols; mesh.triangles = tris;
                    mesh.RecalculateBounds();
                    SaveMesh(mesh, $"Ground_{idx}");
                    var go = new GameObject($"Ground {idx}");
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = LandscapeMat;
                    r.shadowCastingMode = ShadowCastingMode.On;
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
                    idx++;
                }
        }

        static void BuildWater(Transform root)
        {
            // One flat sheet just below the meadow: it only shows where the ground dips (the river).
            var mesh = new Mesh { name = "Water" };
            float y = -1.0f, x0 = 0f, x1 = 140f;
            mesh.vertices = new[] { new Vector3(x0, y, MinZ), new Vector3(x1, y, MinZ), new Vector3(x1, y, MaxZ), new Vector3(x0, y, MaxZ) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.RecalculateBounds();
            SaveMesh(mesh, "Water");
            var go = new GameObject("River");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = WaterMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>A natural sandstone arch to throw through.</summary>
        static void BuildArch(Transform root, Vector3 at, float yaw)
        {
            const int along = 40, around = 14;
            float span = 8f;   // radius of the arch's centre line
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            for (int i = 0; i <= along; i++)
            {
                float u = i / (float)along;
                float ang = Mathf.Lerp(-0.18f, Mathf.PI + 0.18f, u);
                Vector3 c = new Vector3(Mathf.Cos(ang) * span, Mathf.Sin(ang) * span * 1.15f, 0f);
                Vector3 tangent = new Vector3(-Mathf.Sin(ang), Mathf.Cos(ang) * 1.15f, 0f).normalized;
                Vector3 side = Vector3.forward;
                Vector3 up = Vector3.Cross(side, tangent).normalized;
                // Thicker legs, a thinner top.
                float thick = Mathf.Lerp(3.4f, 2.1f, Mathf.Sin(u * Mathf.PI));
                for (int j = 0; j <= around; j++)
                {
                    float a = j / (float)around * Mathf.PI * 2f;
                    Vector3 dir = up * Mathf.Cos(a) + side * Mathf.Sin(a) * 1.5f;
                    Vector3 p = c + dir * thick;
                    float n = Fbm(p.x * 0.35f + 3f, p.y * 0.35f + p.z * 0.2f, 3);
                    p += dir.normalized * (n - 0.5f) * 1.6f;
                    verts.Add(p);
                    norms.Add(dir.normalized);
                    float band = Mathf.Sin(p.y * 2.1f + n * 4f) * 0.5f + 0.5f;
                    Color col = Color.Lerp(new Color(0.64f, 0.33f, 0.18f), new Color(0.82f, 0.52f, 0.31f), band);
                    col.a = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(Vector3.Dot(dir.normalized, Vector3.up) * 0.5f + 0.5f));
                    cols.Add(col);
                }
            }
            for (int i = 0; i < along; i++)
                for (int j = 0; j < around; j++)
                {
                    int a = i * (around + 1) + j, b = a + 1, c = a + around + 1, d = c + 1;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            var mesh = new Mesh { name = "Arch" };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            SaveMesh(mesh, "Arch");
            var go = new GameObject("Sandstone Arch");
            go.transform.SetParent(root, false);
            go.transform.localPosition = at + Vector3.up * Height(at.x, at.z);
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = LandscapeMat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        // ------------------------------------------------------------------ trees and rocks

        /// <summary>A conifer: a short trunk and stacked, slightly drooping cones. Baked colours.</summary>
        public static Mesh PineMesh(int seed)
        {
            var rnd = new System.Random(seed);
            var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            Color bark = new Color(0.33f, 0.22f, 0.14f, 0.7f);
            AddCone(verts, cols, tris, 0f, 0.35f, 0.18f, 3.2f, 6, bark, bark);
            int tiers = 5;
            float height = 10f;
            for (int t = 0; t < tiers; t++)
            {
                float f = t / (float)(tiers - 1);
                float baseY = Mathf.Lerp(2.2f, height - 2.4f, f);
                float r = Mathf.Lerp(2.6f, 0.9f, f) * (0.9f + 0.2f * (float)rnd.NextDouble());
                float h = Mathf.Lerp(3.2f, 2.6f, f);
                float g = (float)rnd.NextDouble() * 0.06f;
                Color low = new Color(0.08f + g, 0.24f + g, 0.11f, 0.45f), high = new Color(0.16f + g, 0.38f + g, 0.17f, 1f);
                AddCone(verts, cols, tris, baseY, r, 0.05f, h, 9, low, high);
            }
            var mesh = new Mesh { name = "Pine " + seed };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            // Soften the normals upward so the canopy reads as foliage, not facets.
            var n = mesh.normals;
            for (int i = 0; i < n.Length; i++) n[i] = (n[i] + Vector3.up * 0.6f).normalized;
            mesh.normals = n;
            mesh.RecalculateBounds();
            return mesh;
        }

        static void AddCone(List<Vector3> v, List<Color> c, List<int> t, float y0, float r0, float r1, float h, int sides, Color low, Color high)
        {
            int b = v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(d * r0 + Vector3.up * (y0 - 0.25f)); c.Add(low);
                v.Add(d * r1 + Vector3.up * (y0 + h)); c.Add(high);
            }
            for (int i = 0; i < sides; i++)
            {
                int a = b + i * 2;
                t.Add(a); t.Add(a + 1); t.Add(a + 2);
                t.Add(a + 1); t.Add(a + 3); t.Add(a + 2);
            }
        }

        static Mesh _pine;
        public static Mesh SharedPine
        {
            get
            {
                if (_pine == null) { EnsureAssets(); _pine = SaveMesh(PineMesh(3), "Pine"); }
                return _pine;
            }
        }

        /// <summary>A pine obstacle on the course: renders with the landscape material; trunk and canopy collide.</summary>
        public static Transform PineObstacle(Transform parent, Vector3 localPos, float scale)
        {
            var go = new GameObject("Tree");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = SharedPine;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = LandscapeMat;
            var trunk = go.AddComponent<CapsuleCollider>();
            trunk.center = new Vector3(0f, 1.6f, 0f); trunk.radius = 0.3f; trunk.height = 3.2f;
            var canopy = go.AddComponent<CapsuleCollider>();
            canopy.center = new Vector3(0f, 6f, 0f); canopy.radius = 1.7f; canopy.height = 8f;
            return go.transform;
        }

        static void BuildForest(Transform root)
        {
            var parent = new GameObject("Forest").transform;
            parent.SetParent(root, false);
            var pine = SharedPine;
            var rnd = new System.Random(11);
            var combine = new List<CombineInstance>();
            int batch = 0, placed = 0;
            for (int i = 0; i < 2600 && placed < 520; i++)
            {
                float x = Mathf.Lerp(-200f, 230f, (float)rnd.NextDouble());
                float z = Mathf.Lerp(-120f, 620f, (float)rnd.NextDouble());
                if (Lane(x, z) > 0.05f || Mesa(x, z) > 0.05f) continue;
                if (Mathf.Abs(x - RiverX(z)) < 12f) continue;
                if (Mathf.Abs(x) < 34f && z < 130f && z > -30f) continue;
                float h = Height(x, z);
                if (Normal(x, z).y < 0.85f) continue;
                // Groves, not an even scatter.
                if (Fbm(x * 0.02f + 70f, z * 0.02f, 3) < 0.5f) continue;
                float s = 1.2f + (float)rnd.NextDouble() * 1.6f;
                var m = Matrix4x4.TRS(new Vector3(x, h - 0.2f, z), Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f), Vector3.one * s);
                combine.Add(new CombineInstance { mesh = pine, transform = m });
                placed++;
                if (combine.Count >= 60) { FlushForest(parent, combine, batch++); }
            }
            if (combine.Count > 0) FlushForest(parent, combine, batch++);
            Debug.Log($"[DISX] Landscape: {placed} pines in {batch} batches");
        }

        static void FlushForest(Transform parent, List<CombineInstance> combine, int index)
        {
            var mesh = new Mesh { name = "Forest " + index, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(combine.ToArray(), true, true);
            mesh.RecalculateBounds();
            SaveMesh(mesh, "Forest_" + index);
            var go = new GameObject("Forest " + index);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = LandscapeMat;
            combine.Clear();
        }

        static Mesh BoulderMesh(int seed)
        {
            var rnd = new System.Random(seed);
            var src = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var v = src.vertices;
            var cols = new Color[v.Length];
            float ox = (float)rnd.NextDouble() * 50f;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 d = v[i].normalized;
                float n = Fbm(d.x * 1.6f + ox, d.y * 1.6f + d.z * 1.3f, 3);
                v[i] = Vector3.Scale(d * (0.5f + (n - 0.5f) * 0.45f), new Vector3(1.2f, 0.75f, 1f));
                float g = 0.55f + n * 0.15f;
                cols[i] = new Color(g, g * 0.98f, g * 0.92f, Mathf.Clamp01(0.55f + d.y * 0.45f));
            }
            var m = new Mesh { name = "Boulder " + seed };
            m.vertices = v; m.triangles = src.triangles; m.colors = cols;
            m.RecalculateNormals(); m.RecalculateBounds();
            return SaveMesh(m, "Boulder_" + seed);
        }

        static void BuildBoulders(Transform root)
        {
            var parent = new GameObject("Boulders").transform;
            parent.SetParent(root, false);
            var meshes = new[] { BoulderMesh(1), BoulderMesh(2), BoulderMesh(3) };
            var rnd = new System.Random(5);
            for (int i = 0; i < 40; i++)
            {
                float x = Mathf.Lerp(-150f, 170f, (float)rnd.NextDouble());
                float z = Mathf.Lerp(-60f, 450f, (float)rnd.NextDouble());
                if (Lane(x, z) > 0.2f) continue;
                float s = 1.5f + (float)rnd.NextDouble() * 4.5f;
                var go = new GameObject("Boulder");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3(x, Height(x, z) - s * 0.15f, z);
                go.transform.localRotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
                go.transform.localScale = Vector3.one * s;
                var mesh = meshes[i % meshes.Length];
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = LandscapeMat;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        }

        /// <summary>A big inverted sphere for the sky, drawn behind everything.</summary>
        public static GameObject BuildSky()
        {
            EnsureAssets();
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Sky Dome";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.localScale = Vector3.one * 1800f;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = SkyMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }
    }
}
