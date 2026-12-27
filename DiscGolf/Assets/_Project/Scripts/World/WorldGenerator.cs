using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DiscGolf.World
{
    /// <summary>
    /// Builds the landscape at run time from a <see cref="WorldRecipe"/>: ground with granite walls,
    /// meadows and a river, red sandstone mesas and arches, waterfalls with mist and a rainbow, pine
    /// forest and boulders. Nothing is a stored asset: shapes and colours come from seeded noise, so
    /// every seed is a different place. Light is the real-time sun with shadows plus sky light; the
    /// occlusion in hollows and under overhangs is worked out once while generating and stored in the
    /// vertex colours, which is what "baking" can mean for a world made on the fly.
    /// Work is spread over frames so the headset never stalls.
    /// </summary>
    public class WorldGenerator : MonoBehaviour
    {
        public WorldRecipe Recipe = new WorldRecipe();
        public Material LandscapeMaterial;
        public Material WaterMaterial;
        public Material WaterfallMaterial;
        public Material RainbowMaterial;
        public Material MistMaterial;
        [Tooltip("Build when the scene starts. Off: call Generate yourself.")]
        public bool GenerateOnStart = true;
        [Tooltip("A new place every launch (a fresh seed and a varied recipe).")]
        public bool NewPlaceEachLaunch = true;
        [Tooltip("Where the generated world goes (it moves with the course). Empty: under this object.")]
        public Transform Parent;

        [Header("Detail (scaled by device)")]
        public float CellSize = 6f;
        public int MaxPines = 520;

        public bool IsReady { get; private set; }
        public float Progress { get; private set; }
        public Transform Root { get; private set; }
        public float LastBuildSeconds { get; private set; }
        /// <summary>Where sounds belong, in the generated root's space: the foot of each fall, some trees.</summary>
        public readonly List<Vector3> WaterfallSpots = new List<Vector3>();
        public readonly List<Vector3> TreeSpots = new List<Vector3>();

        public const float MinX = -560f, MaxX = 560f, MinZ = -320f, MaxZ = 880f;
        const int ChunkCells = 40;

        float _ox, _oz;            // noise offsets from the seed
        float[,] _h; int _nx, _nz; // height grid
        System.Random _rnd;
        readonly List<Mesh> _owned = new List<Mesh>();

        void Start()
        {
            DeviceQuality.Apply(this);
            if (NewPlaceEachLaunch) Recipe = WorldRecipe.Varied(System.Environment.TickCount & 0x7fffffff);
            if (GenerateOnStart) StartCoroutine(Generate());
        }

        /// <summary>Builds the whole world in one go (editor tools and tests).</summary>
        public void GenerateNow()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(Generate());
            while (stack.Count > 0)
            {
                var e = stack.Peek();
                if (!e.MoveNext()) { stack.Pop(); continue; }
                if (e.Current is IEnumerator inner) stack.Push(inner);
            }
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void OnDestroy() { foreach (var m in _owned) Kill(m); }

        // ------------------------------------------------------------------ the shape of the land

        float Fbm(float x, float z, int octaves = 4)
        {
            float a = 0.5f, f = 1f, s = 0f, n = 0f;
            for (int i = 0; i < octaves; i++) { s += a * Mathf.PerlinNoise(x * f + _ox + 17.3f * i, z * f + _oz - 9.1f * i); n += a; a *= 0.5f; f *= 2.03f; }
            return s / n;
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        public float RiverX(float z)
        {
            var r = Recipe;
            return r.RiverOffset + 14f * Mathf.Sin(z / 47f + _ox) + 6f * Mathf.Sin(z / 19f + 1.3f + _oz);
        }

        bool HasRiver => Mathf.Abs(Recipe.RiverOffset) > 1f;

        /// <summary>How much of the play lane is kept flat, 0..1.</summary>
        public float Lane(float x, float z)
        {
            var r = Recipe;
            float lx = 1f - Mathf.InverseLerp(r.LaneHalfWidth - 4f, r.LaneHalfWidth + 18f, Mathf.Abs(x));
            float lz = Mathf.InverseLerp(-40f, -18f, z) * (1f - Mathf.InverseLerp(r.LaneLength - 15f, r.LaneLength + 20f, z));
            return Mathf.Clamp01(lx) * Mathf.Clamp01(lz);
        }

        float Cliff(float d, float n)
        {
            if (d <= 0f) return 0f;
            float H = Recipe.WallHeight;
            float talus = Smooth(0f, 45f, d) * (22f + 18f * n);
            float wall = Smooth(30f, 75f, d) * H * (0.7f + 0.7f * n);
            return talus + wall + Mathf.Max(0f, d - 75f) * 0.6f;
        }

        float WallFootLeft(float z) => Recipe.ValleyHalfWidth * 0.95f + Fbm(z * 0.006f, 3.3f, 3) * 70f;
        float WallFootRight(float z) => Recipe.ValleyHalfWidth * 1.05f + Fbm(z * 0.006f, 8.1f, 3) * 70f;

        /// <summary>Red sandstone mesas on the near left: 0..1 where the rock stands.</summary>
        float Mesa(float x, float z)
        {
            float d = Recipe.Desert;
            if (d <= 0.01f || x > -55f || x < -60f - 100f * d || z < -10f || z > 80f + 200f * d) return 0f;
            float n = Fbm(x * 0.018f + 40f, z * 0.018f, 3);
            float edge = Smooth(0.60f - 0.1f * d, 0.68f - 0.1f * d, n);
            return edge * Smooth(-55f, -75f, x);
        }

        /// <summary>Ground height at a point in course space (before generation, from the formula).</summary>
        public float HeightFormula(float x, float z)
        {
            var r = Recipe;
            float h = (Fbm(x * 0.008f, z * 0.008f) - 0.5f) * r.Rolling + (Fbm(x * 0.035f, z * 0.035f) - 0.5f) * 1.6f;
            h *= 1f - Lane(x, z);
            h += Cliff(-x - WallFootLeft(z), Fbm(x * 0.01f, z * 0.01f + 50f, 2));
            h += Cliff(x - WallFootRight(z), Fbm(x * 0.01f + 30f, z * 0.01f, 2));
            float nf = Fbm(x * 0.007f + 12f, 5.5f, 3);
            h += Cliff(z - (r.ValleyLength + nf * 90f), Fbm(x * 0.012f, z * 0.012f + 9f, 2)) * 0.9f;
            h += Smooth(-150f, -260f, z) * 40f;
            float m = Mesa(x, z);
            h += m * (16f + 10f * Fbm(x * 0.05f, z * 0.05f, 2));
            h = Mathf.Max(h, -0.7f);  // the river sheet sits at -1: keep dry land above it
            if (HasRiver)
            {
                float dr = Mathf.Abs(x - RiverX(z));
                h -= 2.1f * (1f - Smooth(r.RiverWidth * 0.5f, r.RiverWidth * 1.2f, dr)) * (1f - Lane(x, z));
            }
            return h;
        }

        /// <summary>Ground height from the generated grid (fast), in course space.</summary>
        public float HeightAt(float x, float z)
        {
            if (_h == null) return HeightFormula(x, z);
            float gx = (x - MinX) / CellSize, gz = (z - MinZ) / CellSize;
            int ix = Mathf.Clamp(Mathf.FloorToInt(gx), 0, _nx - 1), iz = Mathf.Clamp(Mathf.FloorToInt(gz), 0, _nz - 1);
            float fx = Mathf.Clamp01(gx - ix), fz = Mathf.Clamp01(gz - iz);
            float a = Mathf.Lerp(_h[ix, iz], _h[ix + 1, iz], fx), b = Mathf.Lerp(_h[ix, iz + 1], _h[ix + 1, iz + 1], fx);
            return Mathf.Lerp(a, b, fz);
        }

        Vector3 GridNormal(int i, int j)
        {
            int i0 = Mathf.Max(i - 1, 0), i1 = Mathf.Min(i + 1, _nx), j0 = Mathf.Max(j - 1, 0), j1 = Mathf.Min(j + 1, _nz);
            float hx = (_h[i1, j] - _h[i0, j]) / ((i1 - i0) * CellSize);
            float hz = (_h[i, j1] - _h[i, j0]) / ((j1 - j0) * CellSize);
            return new Vector3(-hx, 1f, -hz).normalized;
        }

        float GridOcclusion(int i, int j)
        {
            // How far the ground around rises above this point, in a few directions and two radii.
            float h = _h[i, j], sum = 0f;
            int[] dx = { 1, -1, 0, 0, 1, -1, 1, -1 }, dz = { 0, 0, 1, -1, 1, 1, -1, -1 };
            foreach (int r in new[] { 2, 6 })
                for (int k = 0; k < 8; k++)
                {
                    int a = Mathf.Clamp(i + dx[k] * r, 0, _nx), b = Mathf.Clamp(j + dz[k] * r, 0, _nz);
                    float rise = (_h[a, b] - h) / (r * CellSize * (k < 4 ? 1f : 1.414f));
                    sum += Mathf.Clamp01(rise);
                }
            return Mathf.Clamp01(1f - sum / 16f * 1.6f);
        }

        Color GroundColor(float x, float z, float h, Vector3 n, float ao)
        {
            var r = Recipe;
            float slope = 1f - n.y;
            float v = Fbm(x * 0.03f + 7f, z * 0.03f, 3);
            float v2 = Fbm(x * 0.12f, z * 0.12f + 3f, 2);
            Color c = Color.Lerp(r.GrassA, r.GrassB, v);
            c = Color.Lerp(c, new Color(0.60f, 0.62f, 0.26f), Smooth(0.62f, 0.78f, v2) * 0.6f);
            if (HasRiver)
            {
                float dr = Mathf.Abs(x - RiverX(z));
                c = Color.Lerp(c, new Color(0.18f, 0.40f, 0.15f), (1f - Smooth(8f, 30f, dr)) * 0.6f);
                c = Color.Lerp(c, new Color(0.58f, 0.53f, 0.42f), 1f - Smooth(r.RiverWidth * 0.6f, r.RiverWidth * 1.1f, dr));
            }
            Color granite = Color.Lerp(r.Granite * 0.93f, new Color(0.72f, 0.64f, 0.50f), Fbm(x * 0.02f, h * 0.05f + z * 0.004f, 3));
            // Dark water streaks down the granite, as on real cliff faces.
            float streak = Smooth(0.55f, 0.75f, Fbm((x + z) * 0.08f, h * 0.004f, 2));
            granite = Color.Lerp(granite, granite * 0.62f, streak * Smooth(0.5f, 0.8f, slope));
            float rock = Smooth(0.22f, 0.42f, slope) + Smooth(60f, 120f, h) * 0.6f;
            c = Color.Lerp(c, granite, Mathf.Clamp01(rock));
            // Green ledges high on the walls where the ground flattens.
            c = Color.Lerp(c, r.GrassA * 0.8f, Smooth(80f, 140f, h) * Smooth(0.25f, 0.08f, slope) * 0.8f);
            float m = Mesa(x, z);
            if (m > 0.01f)
            {
                float band = Mathf.Sin(h * 1.7f + v * 3f) * 0.5f + 0.5f;
                Color red = Color.Lerp(r.Sandstone * 0.9f, r.Sandstone * 1.15f + new Color(0.05f, 0.08f, 0.06f), band);
                c = Color.Lerp(c, red, Mathf.Clamp01(m * (0.5f + slope * 2f)));
            }
            c.a = ao;
            return c;
        }

        // ------------------------------------------------------------------ generation

        public IEnumerator Generate()
        {
            IsReady = false;
            Progress = 0f;
            float t0 = Time.realtimeSinceStartup;
            var rs = new System.Random(Recipe.Seed);
            _ox = (float)rs.NextDouble() * 1000f; _oz = (float)rs.NextDouble() * 1000f;
            _rnd = new System.Random(Recipe.Seed * 7919 + 13);

            if (Root != null) Kill(Root.gameObject);
            foreach (var m in _owned) Kill(m);
            _owned.Clear();
            WaterfallSpots.Clear(); TreeSpots.Clear();
            Root = new GameObject("Generated World").transform;
            Root.SetParent(Parent != null ? Parent : transform, false);

            // Heights, a row of the grid at a time.
            _nx = Mathf.CeilToInt((MaxX - MinX) / CellSize); _nz = Mathf.CeilToInt((MaxZ - MinZ) / CellSize);
            _h = new float[_nx + 1, _nz + 1];
            float budget = 0.008f, frameStart = Time.realtimeSinceStartup;
            for (int j = 0; j <= _nz; j++)
            {
                for (int i = 0; i <= _nx; i++) _h[i, j] = HeightFormula(MinX + i * CellSize, MinZ + j * CellSize);
                Progress = 0.4f * j / _nz;
                if (Time.realtimeSinceStartup - frameStart > budget) { yield return null; frameStart = Time.realtimeSinceStartup; }
            }

            var ground = new GameObject("Ground").transform;
            ground.SetParent(Root, false);
            int chunks = 0, total = Mathf.CeilToInt(_nx / (float)ChunkCells) * Mathf.CeilToInt(_nz / (float)ChunkCells);
            for (int cz = 0; cz < _nz; cz += ChunkCells)
                for (int cx = 0; cx < _nx; cx += ChunkCells)
                {
                    BuildChunk(ground, cx, cz, chunks);
                    chunks++;
                    Progress = 0.4f + 0.35f * chunks / total;
                    yield return null;
                }

            if (HasRiver) BuildWater();
            for (int a = 0; a < Recipe.Arches; a++)
            {
                float z = 45f + a * 55f + (float)_rnd.NextDouble() * 20f;
                float x = -(Recipe.LaneHalfWidth + 2f + (float)_rnd.NextDouble() * 12f) * (a % 2 == 0 ? 1f : -1f);
                BuildArch(new Vector3(x, 0f, z), (float)_rnd.NextDouble() * 50f - 25f, 6.5f + (float)_rnd.NextDouble() * 3f, a);
                yield return null;
            }
            for (int w = 0; w < Recipe.Waterfalls; w++) { BuildWaterfall(w); yield return null; }
            Progress = 0.85f;
            yield return BuildForest();
            BuildBoulders();
            Progress = 1f;
            IsReady = true;
            LastBuildSeconds = Time.realtimeSinceStartup - t0;
            Debug.Log($"[DISX] World: seed {Recipe.Seed} built in {LastBuildSeconds:0.0} s ({chunks} ground chunks, cell {CellSize} m)");
        }

        Mesh Own(Mesh m) { _owned.Add(m); return m; }

        GameObject AddMesh(string name, Transform parent, Mesh mesh, Material mat, bool collide, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collide) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        void BuildChunk(Transform parent, int cx, int cz, int index)
        {
            int w = Mathf.Min(ChunkCells, _nx - cx), d = Mathf.Min(ChunkCells, _nz - cz);
            var verts = new Vector3[(w + 1) * (d + 1)];
            var norms = new Vector3[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[w * d * 6];
            for (int j = 0; j <= d; j++)
                for (int i = 0; i <= w; i++)
                {
                    int gi = cx + i, gj = cz + j;
                    float x = MinX + gi * CellSize, z = MinZ + gj * CellSize, h = _h[gi, gj];
                    var n = GridNormal(gi, gj);
                    int k = j * (w + 1) + i;
                    verts[k] = new Vector3(x, h, z);
                    norms[k] = n;
                    cols[k] = GroundColor(x, z, h, n, GridOcclusion(gi, gj));
                }
            int t = 0;
            for (int j = 0; j < d; j++)
                for (int i = 0; i < w; i++)
                {
                    int a = j * (w + 1) + i, b = a + 1, c = a + (w + 1), e = c + 1;
                    // Split each cell along the shorter diagonal so ridges don't zig-zag.
                    if (Mathf.Abs(verts[a].y - verts[e].y) < Mathf.Abs(verts[b].y - verts[c].y))
                    { tris[t++] = a; tris[t++] = c; tris[t++] = e; tris[t++] = a; tris[t++] = e; tris[t++] = b; }
                    else
                    { tris[t++] = a; tris[t++] = c; tris[t++] = b; tris[t++] = b; tris[t++] = c; tris[t++] = e; }
                }
            var mesh = Own(new Mesh { name = "Ground " + index });
            mesh.vertices = verts; mesh.normals = norms; mesh.colors = cols; mesh.triangles = tris;
            mesh.RecalculateBounds();
            AddMesh("Ground " + index, parent, mesh, LandscapeMaterial, true);
        }

        void BuildWater()
        {
            // A sheet just below the meadow: it only shows where the ground dips (the river).
            var mesh = Own(new Mesh { name = "Water" });
            float y = -1.0f, x0 = Recipe.RiverOffset - 60f, x1 = Recipe.RiverOffset + 60f;
            mesh.vertices = new[] { new Vector3(x0, y, MinZ), new Vector3(x1, y, MinZ), new Vector3(x1, y, MaxZ), new Vector3(x0, y, MaxZ) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.RecalculateBounds();
            AddMesh("River", Root, mesh, WaterMaterial, false, false);
        }

        // ------------------------------------------------------------------ features

        void BuildArch(Vector3 at, float yaw, float span, int index)
        {
            const int along = 40, around = 14;
            float seed = (float)_rnd.NextDouble() * 100f;
            float lean = ((float)_rnd.NextDouble() - 0.5f) * 0.3f;
            var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            for (int i = 0; i <= along; i++)
            {
                float u = i / (float)along;
                float ang = Mathf.Lerp(-0.2f, Mathf.PI + 0.2f, u);
                Vector3 c = new Vector3(Mathf.Cos(ang) * span, Mathf.Sin(ang) * span * 1.2f, Mathf.Sin(ang) * lean * span);
                Vector3 tangent = new Vector3(-Mathf.Sin(ang), Mathf.Cos(ang) * 1.2f, Mathf.Cos(ang) * lean).normalized;
                Vector3 up = Vector3.Cross(Vector3.forward, tangent).normalized;
                Vector3 side = Vector3.Cross(tangent, up).normalized;
                float thick = Mathf.Lerp(3.6f, 2.0f, Mathf.Sin(u * Mathf.PI)) * span / 8f;
                for (int j = 0; j <= around; j++)
                {
                    float a = j / (float)around * Mathf.PI * 2f;
                    Vector3 dir = up * Mathf.Cos(a) + side * Mathf.Sin(a) * 1.5f;
                    Vector3 p = c + dir * thick;
                    float n = Mathf.PerlinNoise(p.x * 0.35f + seed, p.y * 0.35f + p.z * 0.2f) * 0.6f + Mathf.PerlinNoise(p.x * 1.1f, p.y * 1.1f + seed) * 0.4f;
                    p += dir.normalized * (n - 0.5f) * 1.8f * span / 8f;
                    verts.Add(p);
                    float band = Mathf.Sin(p.y * 2.1f + n * 4f) * 0.5f + 0.5f;
                    Color col = Color.Lerp(Recipe.Sandstone * 0.88f, Recipe.Sandstone * 1.15f + new Color(0.05f, 0.08f, 0.06f), band);
                    col.a = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(Vector3.Dot(dir.normalized, Vector3.up) * 0.5f + 0.5f));
                    cols.Add(col);
                }
            }
            for (int i = 0; i < along; i++)
                for (int j = 0; j < around; j++)
                {
                    int a = i * (around + 1) + j, b = a + 1, c = a + around + 1, d = c + 1;
                    tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c);
                }
            var mesh = Own(new Mesh { name = "Arch " + index });
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = AddMesh("Sandstone Arch " + index, Root, mesh, LandscapeMaterial, true);
            go.transform.localPosition = new Vector3(at.x, HeightAt(at.x, at.z) - 0.5f, at.z);
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        /// <summary>
        /// A waterfall down a granite wall: a sheet of falling water hugging the face, mist where it
        /// lands, and a faint rainbow in the mist on the sunny side.
        /// </summary>
        void BuildWaterfall(int index)
        {
            bool left = index % 2 == 0;
            float z = 180f + index * 140f + (float)_rnd.NextDouble() * 60f;
            float foot = left ? -WallFootLeft(z) : WallFootRight(z);
            float sign = left ? -1f : 1f;
            // Walk up the face, from the base of the wall to the lip.
            const int steps = 24;
            var pts = new List<Vector3>();
            for (int s = 0; s <= steps; s++)
            {
                float d = Mathf.Lerp(78f, 26f, s / (float)steps);  // from the lip down to the foot
                float x = foot + sign * d;
                float h = HeightAt(x, z);
                pts.Add(new Vector3(x - sign * 3f, h + 1.5f, z));
            }
            float width = 9f + (float)_rnd.NextDouble() * 8f;
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            float v = 0f;
            for (int s = 0; s < pts.Count; s++)
            {
                if (s > 0) v += Vector3.Distance(pts[s], pts[s - 1]);
                float wv = width * Mathf.Lerp(0.6f, 1.2f, s / (float)steps);
                verts.Add(pts[s] + Vector3.forward * wv * 0.5f); uvs.Add(new Vector2(0f, v / 40f));
                verts.Add(pts[s] - Vector3.forward * wv * 0.5f); uvs.Add(new Vector2(1f, v / 40f));
                if (s > 0) { int a = s * 2; tris.AddRange(new[] { a - 2, a, a - 1, a - 1, a, a + 1 }); }
            }
            var mesh = Own(new Mesh { name = "Waterfall " + index });
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AddMesh("Waterfall " + index, Root, mesh, WaterfallMaterial, false, false);

            Vector3 basePt = pts[pts.Count - 1];
            WaterfallSpots.Add(basePt);
            if (MistMaterial != null)
            {
                var mistGo = new GameObject("Mist " + index);
                mistGo.transform.SetParent(Root, false);
                mistGo.transform.localPosition = basePt + Vector3.right * -sign * 4f;
                var ps = mistGo.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true; main.startLifetime = 7f; main.startSpeed = 2.5f; main.startSize = new ParticleSystem.MinMaxCurve(10f, 22f);
                main.startColor = new Color(1f, 1f, 1f, 0.16f); main.maxParticles = 60; main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.gravityModifier = -0.02f; main.playOnAwake = true; main.prewarm = true;
                var em = ps.emission; em.rateOverTime = 8f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = width * 0.6f;
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var r = mistGo.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = MistMaterial;
                ps.Play();
            }
            if (RainbowMaterial != null)
            {
                // A bow of light in the mist, an arc standing in front of the falls.
                const int seg = 32;
                var rv = new List<Vector3>(); var ruv = new List<Vector2>(); var rt = new List<int>();
                float R = 26f, band = 4f;
                for (int s = 0; s <= seg; s++)
                {
                    float a = Mathf.Lerp(0.15f, Mathf.PI - 0.15f, s / (float)seg);
                    Vector3 dir = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                    rv.Add(dir * R); ruv.Add(new Vector2(s / (float)seg, 0f));
                    rv.Add(dir * (R - band)); ruv.Add(new Vector2(s / (float)seg, 1f));
                    if (s > 0) { int k = s * 2; rt.AddRange(new[] { k - 2, k - 1, k, k - 1, k + 1, k }); }
                }
                var rm = Own(new Mesh { name = "Rainbow " + index });
                rm.SetVertices(rv); rm.SetUVs(0, ruv); rm.SetTriangles(rt, 0); rm.RecalculateBounds();
                var bow = AddMesh("Rainbow " + index, Root, rm, RainbowMaterial, false, false);
                bow.transform.localPosition = basePt + Vector3.right * -sign * 22f + Vector3.down * 6f;
            }
        }

        IEnumerator BuildForest()
        {
            var parent = new GameObject("Forest").transform;
            parent.SetParent(Root, false);
            var variants = new Mesh[4];
            for (int i = 0; i < variants.Length; i++) variants[i] = Own(Shapes.Pine(Recipe.Seed * 31 + i));
            var combine = new List<CombineInstance>();
            int placed = 0, batch = 0, target = Mathf.RoundToInt(MaxPines * Mathf.Clamp01(Recipe.Forest * 1.6f));
            float lx0 = -WallFootLeft(0f) + 15f, lx1 = WallFootRight(0f) - 15f;
            for (int i = 0; i < target * 6 && placed < target; i++)
            {
                float x = Mathf.Lerp(lx0, lx1, (float)_rnd.NextDouble());
                float z = Mathf.Lerp(-120f, Recipe.ValleyLength - 20f, (float)_rnd.NextDouble());
                if (Lane(x, z) > 0.05f || Mesa(x, z) > 0.05f) continue;
                if (HasRiver && Mathf.Abs(x - RiverX(z)) < Recipe.RiverWidth * 1.3f) continue;
                if (Mathf.Abs(x) < Recipe.LaneHalfWidth + 4f && z < Recipe.LaneLength + 30f && z > -30f) continue;
                float h = HeightAt(x, z);
                if (HeightAt(x + 3f, z) - HeightAt(x - 3f, z) > 2.5f || HeightAt(x, z + 3f) - HeightAt(x, z - 3f) > 2.5f) continue;
                if (Fbm(x * 0.02f + 70f, z * 0.02f, 3) < 0.62f - Recipe.Forest * 0.25f) continue;  // groves, not an even scatter
                float s = 1.2f + (float)_rnd.NextDouble() * 1.6f;
                var m = Matrix4x4.TRS(new Vector3(x, h - 0.2f, z), Quaternion.Euler(0f, (float)_rnd.NextDouble() * 360f, 0f), new Vector3(s, s * (0.9f + 0.3f * (float)_rnd.NextDouble()), s));
                combine.Add(new CombineInstance { mesh = variants[placed % variants.Length], transform = m });
                if (placed % 7 == 0) TreeSpots.Add(new Vector3(x, h + 6f * s, z));
                placed++;
                if (combine.Count >= 60) { FlushForest(parent, combine, batch++); yield return null; }
            }
            if (combine.Count > 0) FlushForest(parent, combine, batch++);
        }

        void FlushForest(Transform parent, List<CombineInstance> combine, int index)
        {
            var mesh = Own(new Mesh { name = "Forest " + index, indexFormat = IndexFormat.UInt32 });
            mesh.CombineMeshes(combine.ToArray(), true, true);
            mesh.RecalculateBounds();
            AddMesh("Forest " + index, parent, mesh, LandscapeMaterial, false);
            combine.Clear();
        }

        void BuildBoulders()
        {
            var parent = new GameObject("Boulders").transform;
            parent.SetParent(Root, false);
            var meshes = new Mesh[3];
            for (int i = 0; i < meshes.Length; i++) meshes[i] = Own(Shapes.Boulder(Recipe.Seed * 17 + i, Recipe.Granite));
            for (int i = 0; i < Recipe.Boulders; i++)
            {
                float x = Mathf.Lerp(-WallFootLeft(0f) + 20f, WallFootRight(0f) - 20f, (float)_rnd.NextDouble());
                float z = Mathf.Lerp(-60f, Recipe.ValleyLength * 0.7f, (float)_rnd.NextDouble());
                if (Lane(x, z) > 0.2f) continue;
                float s = 1.5f + (float)_rnd.NextDouble() * 4.5f;
                var mesh = meshes[i % meshes.Length];
                var go = AddMesh("Boulder", parent, mesh, LandscapeMaterial, true);
                go.transform.localPosition = new Vector3(x, HeightAt(x, z) - s * 0.15f, z);
                go.transform.localRotation = Quaternion.Euler(0f, (float)_rnd.NextDouble() * 360f, 0f);
                go.transform.localScale = Vector3.one * s;
            }
        }
    }
}
