using System.IO;
using UnityEditor;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Packs the scanned surfaces (ambientCG, CC0) into two texture arrays for the landscape shader:
    /// one of surface grain, one of bumps. The grain is stored as a ratio to its own average colour,
    /// so the shader multiplies it onto the colours the generator picks: the course keeps its own
    /// colours (and AI-made courses their variety), the surfaces gain real detail.
    ///
    /// Sources live in DiscGolf/TextureSources/&lt;id&gt;/ (not in git; download the 1K-JPG sets from
    /// ambientcg.com by these ids to rebuild). The order is the layer order the shader uses.
    /// </summary>
    public static class SurfaceAtlas
    {
        public static readonly string[] Layers =
        {
            "Ground037", // 0 meadow: grass and dirt
            "Grass004",  // 1 lawn
            "Ground103", // 2 desert dirt
            "Ground078", // 3 forest floor
            "Rock030",   // 4 granite
            "Rock061",   // 5 layered sandstone
            "Rock063",   // 6 mossy rock
            "Bark014",   // 7 bark
            "Moss002",   // 8 foliage
        };
        const int Tile = 1024, Cols = 3, Rows = 3;
        const string Dir = "Assets/_Project/Landscape";
        public const string AlbedoPath = Dir + "/SurfaceGrain.jpg";
        public const string NormalPath = Dir + "/SurfaceBumps.jpg";

        public static Texture2DArray Grain => AssetDatabase.LoadAssetAtPath<Texture2DArray>(AlbedoPath);
        public static Texture2DArray Bumps => AssetDatabase.LoadAssetAtPath<Texture2DArray>(NormalPath);

        /// <summary>Builds the two arrays if the sources are there and the arrays are missing.</summary>
        public static void EnsureBuilt()
        {
            if (File.Exists(AlbedoPath) && File.Exists(NormalPath)) return;
            Build();
        }

        [MenuItem("DiscGolf/Rebuild surface textures")]
        public static void Build()
        {
            string src = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TextureSources"));
            if (!Directory.Exists(src)) { Debug.LogWarning("[DISX] Surface textures: no TextureSources folder, keeping the plain look"); return; }
            var albedo = new Texture2D(Tile * Cols, Tile * Rows, TextureFormat.RGBA32, false, true);
            var normal = new Texture2D(Tile * Cols, Tile * Rows, TextureFormat.RGBA32, false, true);
            for (int l = 0; l < Layers.Length; l++)
            {
                string id = Layers[l];
                var col = Load(Path.Combine(src, id, $"{id}_1K-JPG_Color.jpg"), false);
                var nrm = Load(Path.Combine(src, id, $"{id}_1K-JPG_NormalGL.jpg"), true);
                var ao = Load(Path.Combine(src, id, $"{id}_1K-JPG_AmbientOcclusion.jpg"), true);
                if (col == null || nrm == null) { Debug.LogError($"[DISX] Surface textures: {id} missing"); return; }
                var c = Resize(col).GetPixels();
                var n = Resize(nrm).GetPixels();
                var a = ao != null ? Resize(ao).GetPixels() : null;
                // Linear colour times occlusion, then divide by the average: 1 means "as the
                // generator painted it". Stored at 0.4 so highlights up to 2.5x survive 8 bits.
                Vector3 mean = Vector3.zero;
                var lin = new Vector3[c.Length];
                for (int i = 0; i < c.Length; i++)
                {
                    Color L = c[i].linear;
                    float occ = a != null ? Mathf.Lerp(1f, a[i].r, 0.7f) : 1f;
                    lin[i] = new Vector3(L.r, L.g, L.b) * occ;
                    mean += lin[i];
                }
                mean /= c.Length;
                var outC = new Color[c.Length];
                for (int i = 0; i < c.Length; i++)
                {
                    Vector3 r = new Vector3(lin[i].x / Mathf.Max(mean.x, 1e-4f), lin[i].y / Mathf.Max(mean.y, 1e-4f), lin[i].z / Mathf.Max(mean.z, 1e-4f));
                    // Keep only some of the scan's own colour variation (moss in cracks, bark tones),
                    // the rest becomes brightness.
                    float lum = (r.x + r.y + r.z) / 3f;
                    r = Vector3.Lerp(new Vector3(lum, lum, lum), r, 0.3f);
                    outC[i] = new Color(Mathf.Clamp01(r.x * 0.4f), Mathf.Clamp01(r.y * 0.4f), Mathf.Clamp01(r.z * 0.4f), 1f);
                }
                int ox = (l % Cols) * Tile, oy = (Rows - 1 - l / Cols) * Tile;
                albedo.SetPixels(ox, oy, Tile, Tile, outC);
                normal.SetPixels(ox, oy, Tile, Tile, n);
                Debug.Log($"[DISX] Surface textures: layer {l} {id}, mean colour {mean.x:0.000} {mean.y:0.000} {mean.z:0.000}");
            }
            albedo.Apply(); normal.Apply();
            Save(albedo, AlbedoPath);
            Save(normal, NormalPath);
        }

        static Texture2D Load(string path, bool linear)
        {
            if (!File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear);
            t.LoadImage(File.ReadAllBytes(path));
            return t;
        }

        static Texture2D Resize(Texture2D t)
        {
            if (t.width == Tile && t.height == Tile) return t;
            var rt = RenderTexture.GetTemporary(Tile, Tile, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var o = new Texture2D(Tile, Tile, TextureFormat.RGBA32, false, true);
            o.ReadPixels(new Rect(0, 0, Tile, Tile), 0, 0); o.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            return o;
        }

        static void Save(Texture2D t, string path)
        {
            File.WriteAllBytes(path, t.EncodeToJPG(92));
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            var s = new TextureImporterSettings();
            imp.ReadTextureSettings(s);
            s.textureShape = TextureImporterShape.Texture2DArray;
            s.flipbookColumns = Cols;
            s.flipbookRows = Rows;
            s.sRGBTexture = false;
            s.mipmapEnabled = true;
            s.wrapMode = TextureWrapMode.Repeat;
            s.filterMode = FilterMode.Trilinear;
            s.aniso = 4;
            imp.SetTextureSettings(s);
            imp.maxTextureSize = 4096;
            var android = imp.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 4096;
            android.format = TextureImporterFormat.ASTC_6x6;
            imp.SetPlatformTextureSettings(android);
            imp.SaveAndReimport();
        }
    }
}
