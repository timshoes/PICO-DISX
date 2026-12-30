using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.World
{
    /// <summary>
    /// The light of the place, from the recipe: a clear, fairly high sun whose direction is chosen
    /// per world so most tees and fairways are in sunlight, the sky colours every landscape shader
    /// shares, sky light to match, and a land map baked once at generation. The land map holds what
    /// real-time shadows can't reach: the shade of the valley walls far beyond shadow distance, how
    /// open the sky is (canyons and forest floors get less sky light) and where the ground is near
    /// water. It costs one small texture and one sample per pixel.
    /// The sun is fixed to the land, so it turns with the course when the course turns to the player.
    /// </summary>
    public partial class WorldGenerator
    {
        static readonly int s_Zenith = Shader.PropertyToID("_DisxZenith");
        static readonly int s_Horizon = Shader.PropertyToID("_DisxHorizon");
        static readonly int s_GroundSky = Shader.PropertyToID("_DisxGroundSky");
        static readonly int s_LandMap = Shader.PropertyToID("_DisxLandMap");
        static readonly int s_LandRect = Shader.PropertyToID("_DisxLandRect");
        static readonly int s_LandOn = Shader.PropertyToID("_DisxLandOn");
        static readonly int s_Cloud = Shader.PropertyToID("_DisxCloud");
        static readonly int s_Surface = Shader.PropertyToID("_DisxSurface");
        static readonly int s_WindWaves = Shader.PropertyToID("_DisxWindWaves");
        static readonly int s_Water = Shader.PropertyToID("_DisxWater");

        [Header("Light")]
        [Tooltip("Texels across the land map (sun past the landforms, open sky, water).")]
        public int LandMapSize = 160;

        /// <summary>Unit vector toward the sun, in course space.</summary>
        public Vector3 ToSunCourse { get; private set; } = new Vector3(0.4f, 0.7f, -0.6f).normalized;
        /// <summary>Share of tees, baskets and fairway points in direct sun for the chosen light (0..1).</summary>
        public float SunlitShare { get; private set; }

        Texture2D _landMap;
        Light _sun;

        /// <summary>Sky colours and cloud cover, before anything is built (the room shows the sky early).</summary>
        void SetupSky()
        {
            var r = Recipe;
            r.ClampLight();
            Color zenith = Color.Lerp(new Color(0.30f, 0.52f, 0.86f), new Color(0.12f, 0.33f, 0.80f), r.SkyDepth);
            Color horizon = Color.Lerp(new Color(0.76f, 0.86f, 0.95f), new Color(0.62f, 0.78f, 0.94f), r.SkyDepth);
            // A touch of the sun's warmth in the low sky, never orange.
            horizon = Color.Lerp(horizon, new Color(0.86f, 0.80f, 0.70f), r.SunWarmth * 0.25f);
            Color ground = new Color(0.42f, 0.46f, 0.40f);
            Shader.SetGlobalColor(s_Zenith, new Color(zenith.r, zenith.g, zenith.b, 1f).linear.WithA(1f));
            Shader.SetGlobalColor(s_Horizon, horizon.linear.WithA(Mathf.Lerp(0.6f, 1.4f, r.Haze)));
            Shader.SetGlobalColor(s_GroundSky, ground.linear);
            Shader.SetGlobalFloat(s_Cloud, Mathf.Max(0.02f, r.CloudCover));
            r.ClampGround();
            Shader.SetGlobalVector(s_Surface, new Vector4(r.RockStreaks, r.RockMoss, r.GroundWetness, r.GroundLitter));
            r.ClampPlants();
            Shader.SetGlobalFloat(s_WindWaves, r.WindWaves);
            r.ClampWater();
            Shader.SetGlobalVector(s_Water, new Vector4(r.WaterClarity, r.WaterTint, r.WaterFoam, r.Rainbow));
            DisxLook.Apply(r);

            _sun = RenderSettings.sun;
            if (_sun == null) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { _sun = l; break; }
            if (_sun != null)
            {
                _sun.color = Color.Lerp(new Color(1f, 0.985f, 0.96f), new Color(1f, 0.84f, 0.64f), r.SunWarmth);
                _sun.intensity = r.SunIntensity;
            }

            // Sky light from the same colours: blue from above, a soft mid tone at the horizon, warm
            // green-brown bounce from below. Gamma-space colours, as Unity's ambient expects.
            Color skyAmb = Color.Lerp(zenith, horizon, 0.6f) * 0.80f;   // not so blue that red rock in shade turns lilac
            Color eqAmb = Color.Lerp(horizon, new Color(0.56f, 0.52f, 0.44f), 0.5f) * 0.72f;
            Color gndAmb = new Color(0.27f, 0.25f, 0.19f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = skyAmb;
            RenderSettings.ambientEquatorColor = eqAmb;
            RenderSettings.ambientGroundColor = gndAmb;
            RenderSettings.ambientProbe = TrilightProbe(skyAmb.linear, eqAmb.linear, gndAmb.linear);
        }

        /// <summary>
        /// Spherical harmonics whose value straight up, at the horizon and straight down are the three
        /// colours (solved from Unity's own SH evaluation, so it matches whatever its conventions are).
        /// </summary>
        static float Det(float a, float b, float c, float d, float e, float f, float g, float h, float i)
            => a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);

        static SphericalHarmonicsL2 TrilightProbe(Color up, Color equator, Color down)
        {
            var dirs = new[] { Vector3.up, Vector3.forward, Vector3.down };
            var outc = new Color[3];
            var amb = new SphericalHarmonicsL2(); amb.AddAmbientLight(Color.white);
            var top = new SphericalHarmonicsL2(); top.AddDirectionalLight(Vector3.up, Color.white, 1f);
            amb.Evaluate(dirs, outc); float e0 = outc[0].r;
            top.Evaluate(dirs, outc); float eu = outc[0].r, eh = outc[1].r, ed = outc[2].r;
            var sh = new SphericalHarmonicsL2();
            for (int ch = 0; ch < 3; ch++)
            {
                // up = a e0 + A eu + B ed ; hor = a e0 + A eh + B eh ; down = a e0 + A ed + B eu (Cramer)
                float u = up[ch], h = equator[ch], d = down[ch];
                float det = Det(e0, eu, ed, e0, eh, eh, e0, ed, eu);
                float a = 0f, A = 0f, B = 0f;
                if (Mathf.Abs(det) > 1e-6f)
                {
                    a = Det(u, eu, ed, h, eh, eh, d, ed, eu) / det;
                    A = Det(e0, u, ed, e0, h, eh, e0, d, eu) / det;
                    B = Det(e0, eu, u, e0, eh, h, e0, ed, d) / det;
                }
                else a = h / Mathf.Max(e0, 1e-5f);
                var part = new SphericalHarmonicsL2();
                part.AddAmbientLight(Color.white * a);
                part.AddDirectionalLight(Vector3.up, Color.white * A, 1f);
                part.AddDirectionalLight(Vector3.down, Color.white * B, 1f);
                for (int k = 0; k < 9; k++) sh[ch, k] = part[0, k];
            }
            return sh;
        }

        /// <summary>The points of play that should be in the sun: tees, baskets, along the fairways.</summary>
        System.Collections.Generic.List<Vector3> PlayPoints()
        {
            var pts = new System.Collections.Generic.List<Vector3>();
            if (HasCourse)
                foreach (var h in Course.Holes)
                    for (int k = 0; k <= 4; k++)
                    {
                        Vector2 p = Vector2.Lerp(h.Tee, h.Basket, k / 4f);
                        pts.Add(new Vector3(p.x, HeightAt(p.x, p.y) + 1.2f, p.y));
                    }
            else
                for (int k = 0; k < 6; k++) pts.Add(new Vector3(0f, HeightAt(0f, k * 20f) + 1.2f, k * 20f));
            return pts;
        }

        /// <summary>0 in the shade of the land, 1 in the sun, softened near the edge of a shadow.</summary>
        float SunThroughLand(Vector3 p, Vector3 toSun, float soft)
        {
            float t = 3f, vis = 1f;
            for (int s = 0; s < 48; s++)
            {
                Vector3 q = p + toSun * t;
                if (q.x < MinX || q.x > MaxX || q.z < MinZ || q.z > MaxZ || q.y > 520f) break;
                float above = q.y - HeightAt(q.x, q.z);
                if (above < 0f) return 0f;
                if (soft > 0f) vis = Mathf.Min(vis, above / (soft * t));
                t += 2.5f + t * 0.12f;
            }
            return Mathf.Clamp01(vis);
        }

        static Vector3 SunVector(float azimuthDeg, float elevationDeg)
        {
            float az = azimuthDeg * Mathf.Deg2Rad, el = elevationDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el)).normalized;
        }

        /// <summary>Choose where the sun stands (once the heights exist), and point the light there.</summary>
        void ChooseSun()
        {
            var r = Recipe;
            var pts = PlayPoints();
            float best = -1f, bestAz = 145f;
            if (r.SunAzimuth >= 0f) { bestAz = r.SunAzimuth; best = Lit(bestAz); }
            else
            {
                // Every 15 degrees; ties go to the one nearest a sun from behind the first tee and
                // well to one side (light that rakes across the fairways and gives shape, not flat from behind
                // and not straight into the eyes).
                var rs = new System.Random(r.Seed * 31 + 5);
                float prefer = (rs.NextDouble() < 0.5 ? 125f : 235f) + (float)rs.NextDouble() * 30f - 15f;
                for (int k = 0; k < 24; k++)
                {
                    float az = k * 15f;
                    float lit = Lit(az) - Mathf.Abs(Mathf.DeltaAngle(az, prefer)) / 180f * 0.06f;
                    if (lit > best) { best = lit; bestAz = az; }
                }
                best = Lit(bestAz);
            }
            SunlitShare = best;
            ToSunCourse = SunVector(bestAz, r.SunElevation);
            Debug.Log($"[DISX] Light: sun at {r.SunElevation:0} degrees, from {bestAz:0} degrees; {best * 100f:0}% of play points in sun");
            ApplySun();

            float Lit(float az)
            {
                Vector3 d = SunVector(az, r.SunElevation);
                int n = 0;
                foreach (var p in pts) if (SunThroughLand(p, d, 0f) > 0.5f) n++;
                return pts.Count > 0 ? n / (float)pts.Count : 1f;
            }
        }

        /// <summary>The sun stays fixed to the land: it turns with the course.</summary>
        void ApplySun()
        {
            if (_sun == null || Root == null) return;
            _sun.transform.rotation = Root.rotation * Quaternion.LookRotation(-ToSunCourse, Vector3.up);
        }

        /// <summary>Bake the land map a few rows per frame: sun past the land, open sky, nearness of water.</summary>
        IEnumerator BakeLandMap()
        {
            int n = Mathf.Clamp(LandMapSize, 32, 256);
            var px = new Color32[n * n];
            float w = MaxX - MinX, dpt = MaxZ - MinZ;
            float budget = 0.008f, frameStart = Time.realtimeSinceStartup;
            var water = new float[n * n];
            Vector3 toSun = ToSunCourse;
            var dirs = new Vector2[8];
            for (int k = 0; k < 8; k++) dirs[k] = new Vector2(Mathf.Cos(k * Mathf.PI / 4f), Mathf.Sin(k * Mathf.PI / 4f));
            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    float x = MinX + (i + 0.5f) / n * w, z = MinZ + (j + 0.5f) / n * dpt;
                    float h0 = HeightAt(x, z);
                    float sun = SunThroughLand(new Vector3(x, h0 + 1.5f, z), toSun, 0.06f);
                    // Open sky: how high the land rises around the point, eight ways.
                    float open = 0f;
                    foreach (var dv in dirs)
                    {
                        float maxSin = 0f, t = 8f;
                        for (int s = 0; s < 9; s++)
                        {
                            float qx = x + dv.x * t, qz = z + dv.y * t;
                            float rise = HeightAt(qx, qz) - h0;
                            if (rise > 0f) maxSin = Mathf.Max(maxSin, rise / Mathf.Sqrt(rise * rise + t * t));
                            t *= 1.6f;
                        }
                        open += 1f - maxSin;
                    }
                    open /= dirs.Length;
                    water[j * n + i] = InWater(x, z) ? 0f : 1e4f;
                    px[j * n + i] = new Color32((byte)(sun * 255f), (byte)(Mathf.Clamp01(open) * 255f), 0, 255);
                }
                if (Time.realtimeSinceStartup - frameStart > budget) { yield return null; frameStart = Time.realtimeSinceStartup; }
            }
            // Distance to water (two chamfer passes), then a soft falloff over about 25 m.
            float cell = Mathf.Max(w, dpt) / n, diag = cell * 1.414f;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float v = water[j * n + i];
                    if (i > 0) v = Mathf.Min(v, water[j * n + i - 1] + cell);
                    if (j > 0) v = Mathf.Min(v, water[(j - 1) * n + i] + cell);
                    if (i > 0 && j > 0) v = Mathf.Min(v, water[(j - 1) * n + i - 1] + diag);
                    if (i < n - 1 && j > 0) v = Mathf.Min(v, water[(j - 1) * n + i + 1] + diag);
                    water[j * n + i] = v;
                }
            for (int j = n - 1; j >= 0; j--)
                for (int i = n - 1; i >= 0; i--)
                {
                    float v = water[j * n + i];
                    if (i < n - 1) v = Mathf.Min(v, water[j * n + i + 1] + cell);
                    if (j < n - 1) v = Mathf.Min(v, water[(j + 1) * n + i] + cell);
                    if (i < n - 1 && j < n - 1) v = Mathf.Min(v, water[(j + 1) * n + i + 1] + diag);
                    if (i > 0 && j < n - 1) v = Mathf.Min(v, water[(j + 1) * n + i - 1] + diag);
                    water[j * n + i] = v;
                    px[j * n + i].b = (byte)(Mathf.Exp(-v / 25f) * 255f);
                }

            if (_landMap == null)
            {
                _landMap = new Texture2D(n, n, TextureFormat.RGBA32, false, true) { name = "Land Map", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            }
            else if (_landMap.width != n) _landMap.Reinitialize(n, n);
            _landMap.SetPixels32(px);
            _landMap.Apply(false, false);
            Shader.SetGlobalTexture(s_LandMap, _landMap);
            Shader.SetGlobalVector(s_LandRect, new Vector4(MinX, MinZ, 1f / w, 1f / dpt));
            float shade = 0f, openSum = 0f; foreach (var c in px) { shade += c.r < 128 ? 1f : 0f; openSum += c.g / 255f; }
            Debug.Log($"[DISX] Land map: {n}x{n}, {shade / px.Length * 100f:0}% of the land in the shade of the landforms, sky {openSum / px.Length * 100f:0}% open on average");
            Shader.SetGlobalFloat(s_LandOn, 1f);
        }

        void ReleaseLight()
        {
            Shader.SetGlobalFloat(s_LandOn, 0f);
            if (_landMap != null) Kill(_landMap);
        }
    }

    static class ColorExt
    {
        public static Color WithA(this Color c, float a) { c.a = a; return c; }
    }
}
