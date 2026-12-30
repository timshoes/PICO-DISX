using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.World
{
    /// <summary>
    /// The grass round the player (GrassField.shader): one mesh of blades that wraps round the eye,
    /// rooted on the ground mesh through a height texture, grown where a grass map says. The map is
    /// made here from the same rules as the rest of the ground cover: short on the fairway, long in
    /// the rough, none on paths, rock, sand, water or the tee pads.
    /// </summary>
    public partial class WorldGenerator
    {
        [Header("Grass field")]
        public Material GrassFieldMaterial;
        [Tooltip("Radius of the grass field round the player (m). Set per device tier.")]
        public float GrassFieldRadius = 15f;
        [Tooltip("Blades in the grass field. Set per device tier.")]
        public int GrassFieldBlades = 36000;

        Texture2D _heightTex, _grassMap;
        Vector4 _grassRect;
        static readonly int s_Height = Shader.PropertyToID("_DisxHeight"), s_HeightGrid = Shader.PropertyToID("_DisxHeightGrid"),
            s_HeightSize = Shader.PropertyToID("_DisxHeightSize"), s_GrassMap = Shader.PropertyToID("_DisxGrassMap"),
            s_GrassRect = Shader.PropertyToID("_DisxGrassRect"), s_Field = Shader.PropertyToID("_DisxField");

        void ReleaseGrassField()
        {
            if (_heightTex != null) Kill(_heightTex);
            if (_grassMap != null) Kill(_grassMap);
            _heightTex = null; _grassMap = null;
        }

        void BuildGrassField(Transform parent)
        {
            ReleaseGrassField();
            if (!HasCourse || GrassFieldMaterial == null || GrassFieldBlades <= 0 || _h == null) return;
            float t0 = Time.realtimeSinceStartup;
            // Heights, exactly the ground mesh's grid.
            _heightTex = new Texture2D(_nx + 1, _nz + 1, TextureFormat.RFloat, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Ground Heights" };
            var hv = new float[(_nx + 1) * (_nz + 1)];
            for (int j = 0; j <= _nz; j++) for (int i = 0; i <= _nx; i++) hv[j * (_nx + 1) + i] = _h[i, j];
            _heightTex.SetPixelData(hv, 0); _heightTex.Apply(false, true);

            // The grass map over the holes, 1.5 m a texel.
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            foreach (var h in Course.Holes) { lo = Vector2.Min(lo, Vector2.Min(h.Tee, h.Basket)); hi = Vector2.Max(hi, Vector2.Max(h.Tee, h.Basket)); }
            lo -= Vector2.one * 50f; hi += Vector2.one * 50f;
            const float texel = 1.5f;
            int w = Mathf.CeilToInt((hi.x - lo.x) / texel), d = Mathf.CeilToInt((hi.y - lo.y) / texel);
            var px = new Color32[w * d];
            int grassy = 0;
            for (int j = 0; j < d; j++)
                for (int i = 0; i < w; i++)
                {
                    float x = lo.x + (i + 0.5f) * texel, z = lo.y + (j + 0.5f) * texel;
                    px[j * w + i] = GrassAt(x, z);
                    if (px[j * w + i].a > 0) grassy++;
                }
            _grassMap = new Texture2D(w, d, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Grass Map" };
            _grassMap.SetPixels32(px); _grassMap.Apply(false, true);
            _grassRect = new Vector4(lo.x, lo.y, 1f / (w * texel), 1f / (d * texel));

            // The blades: a jittered grid over a square twice the radius; the shader wraps it round the eye.
            float size = GrassFieldRadius * 2f;
            int n = Mathf.Max(8, Mathf.RoundToInt(Mathf.Sqrt(GrassFieldBlades)));
            float spacing = size / n;
            bool curved = CurvedGrass;
            int per = curved ? 5 : 3, tris = curved ? 3 : 1;
            var verts = new Vector3[n * n * per]; var uvs = new Vector2[verts.Length]; var idx = new int[n * n * tris * 3];
            int v = 0, k = 0;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var p = new Vector3(-GrassFieldRadius + (i + 0.5f) * spacing, 0f, -GrassFieldRadius + (j + 0.5f) * spacing);
                    int s = v;
                    if (curved)
                    {
                        verts[v] = p; uvs[v++] = new Vector2(-1f, 0f);
                        verts[v] = p; uvs[v++] = new Vector2(1f, 0f);
                        verts[v] = p; uvs[v++] = new Vector2(-1f, 0.55f);
                        verts[v] = p; uvs[v++] = new Vector2(1f, 0.55f);
                        verts[v] = p; uvs[v++] = new Vector2(0f, 1f);
                        idx[k++] = s; idx[k++] = s + 2; idx[k++] = s + 1;
                        idx[k++] = s + 1; idx[k++] = s + 2; idx[k++] = s + 3;
                        idx[k++] = s + 2; idx[k++] = s + 4; idx[k++] = s + 3;
                    }
                    else
                    {
                        verts[v] = p; uvs[v++] = new Vector2(-1f, 0f);
                        verts[v] = p; uvs[v++] = new Vector2(1f, 0f);
                        verts[v] = p; uvs[v++] = new Vector2(0f, 1f);
                        idx[k++] = s; idx[k++] = s + 2; idx[k++] = s + 1;
                    }
                }
            var mesh = Own(new Mesh { name = "Grass Field", indexFormat = IndexFormat.UInt32 });
            mesh.vertices = verts; mesh.uv = uvs; mesh.triangles = idx;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1e5f, 1e5f, 1e5f));   // placed by the shader round the eye
            var go = AddMesh("Grass Field", parent, mesh, GrassFieldMaterial, false, false);
            go.transform.SetParent(Root, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            var r = go.GetComponent<MeshRenderer>();
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            PushGrassField();
            Debug.Log($"[DISX] Grass field: {n * n} blades ({(curved ? "curved" : "straight")}), radius {GrassFieldRadius:0} m, map {w}x{d} ({100f * grassy / (w * d):0}% grassy), made in {(Time.realtimeSinceStartup - t0) * 1000f:0} ms");
        }

        void PushGrassField()
        {
            if (_heightTex == null || _grassMap == null) return;
            Shader.SetGlobalTexture(s_Height, _heightTex);
            Shader.SetGlobalVector(s_HeightGrid, new Vector4(MinX, MinZ, CellSize, 1f));
            Shader.SetGlobalVector(s_HeightSize, new Vector4(_nx, _nz, 0f, 0f));
            Shader.SetGlobalTexture(s_GrassMap, _grassMap);
            Shader.SetGlobalVector(s_GrassRect, _grassRect);
            Shader.SetGlobalVector(s_Field, new Vector4(GrassFieldRadius * 2f, GrassFieldRadius, 0.36f * Recipe.GrassHeight,
                GrassFieldRadius * 2f / Mathf.Max(8, Mathf.RoundToInt(Mathf.Sqrt(GrassFieldBlades)))));
            PushGrassBend();
        }

        static readonly int s_GrassPush = Shader.PropertyToID("_DisxGrassPush");
        DiscGolf.Flight.DiscFlight _grassDisc;
        float _grassDiscLook;

        /// <summary>
        /// Tells the grass field where a disc lies (resting or rolling), so the blades bend away from
        /// it as they do from the player's feet. Looks for the disc once a second, not every frame.
        /// </summary>
        void PushGrassBend()
        {
            if (_grassDisc == null && Time.unscaledTime >= _grassDiscLook)
            {
                _grassDiscLook = Time.unscaledTime + 1f;
                _grassDisc = FindFirstObjectByType<DiscGolf.Flight.DiscFlight>();
            }
            var d = _grassDisc;
            bool down = d != null && d.isActiveAndEnabled && (d.Current == DiscGolf.Flight.DiscFlight.State.Resting || d.Current == DiscGolf.Flight.DiscFlight.State.Rolling);
            Shader.SetGlobalVector(s_GrassPush, down ? new Vector4(d.transform.position.x, d.transform.position.y, d.transform.position.z, 0.32f) : Vector4.zero);
        }

        /// <summary>Ground colour (rgb) and blade length (a, 0..255) of the grass field at a point.</summary>
        Color32 GrassAt(float x, float z)
        {
            var none = new Color32(0, 0, 0, 0);
            var hole = Course.Nearest(x, z, out float dist, out _);
            if (hole == null || dist > 48f) return none;
            // (No area test: the grass follows the ground colour, so it thins out as meadow blends into sand.)
            if (UnderSlotRock(x, z) || InWater(x, z) || InWater(x + 1.2f, z) || InWater(x - 1.2f, z) || InWater(x, z + 1.2f) || InWater(x, z - 1.2f)) return none;
            float y = HeightAt(x, z);
            float sx = HeightAt(x + 0.75f, z) - HeightAt(x - 0.75f, z), sz = HeightAt(x, z + 0.75f) - HeightAt(x, z - 0.75f);
            var nrm = new Vector3(-sx / 1.5f, 1f, -sz / 1.5f).normalized;
            if (nrm.y < 0.82f) return none;
            Color g = GroundColor(x, z, y, nrm, 1f);
            // Only where the ground itself is green (not paths, sand, needles or stone).
            float green = g.g - Mathf.Max(g.r, g.b) * 0.95f;
            if (green < 0.005f) return none;
            // Off the tee pads.
            foreach (var h in Course.Holes)
            {
                Vector2 rel = new Vector2(x, z) - (h.Tee - h.Direction * 0.6f);
                float along = Vector2.Dot(rel, h.Direction), across = Mathf.Abs(rel.x * h.Direction.y - rel.y * h.Direction.x);
                if (Mathf.Abs(along) < 2.4f && across < 1.4f) return none;
            }
            float fair = FairwayWeight(x, z);
            float len = Mathf.Lerp(1f, 0.42f, Smooth(0.5f, 0.85f, fair));                 // mown fairway, long rough
            len *= 1f - Smooth(36f, 48f, dist);
            len *= Mathf.Clamp01(green * 18f);
            return new Color32((byte)(Mathf.Clamp01(g.r) * 255f), (byte)(Mathf.Clamp01(g.g) * 255f), (byte)(Mathf.Clamp01(g.b) * 255f), (byte)(Mathf.Clamp01(len) * 255f));
        }
    }
}
