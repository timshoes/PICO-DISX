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
    public partial class WorldGenerator : MonoBehaviour
    {
        static readonly int s_CourseFromWorld = Shader.PropertyToID("_DisxCourseFromWorld");

        /// <summary>The landscape shader textures surfaces in course space, so nothing swims while the course slides.</summary>
        public void PushCourseSpace()
        {
            if (Root != null) Shader.SetGlobalMatrix(s_CourseFromWorld, Root.worldToLocalMatrix);
        }

        void LateUpdate() { PushCourseSpace(); ApplySun(); if (IsReady) { PushGrassField(); TickLife(); } }

        public WorldRecipe Recipe = new WorldRecipe();
        public Material LandscapeMaterial;
        Material _overlay;
        /// <summary>
        /// The landscape material for things laid flat on the ground (paths, tee pads, the footbridge):
        /// drawn pulled a touch toward the eye, so the ground can never poke through and flicker.
        /// </summary>
        Material OverlayMaterial
        {
            get
            {
                if (_overlay == null && LandscapeMaterial != null)
                {
                    _overlay = new Material(LandscapeMaterial) { name = "Landscape Overlay" };
                    _overlay.SetFloat("_ZBias", -2f);
                }
                return _overlay != null ? _overlay : LandscapeMaterial;
            }
        }
        public Material WaterMaterial;
        public Material FoliageMaterial;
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
        public int MaxPines = 1050;
        [Tooltip("Distinct branch-and-needle conifers per world (each placed many times, scaled and turned).")]
        public int NearTreeVariants = 6;
        [Tooltip("Trees this close to a hole (m) are built from branches and needle sprays.")]
        public float NearTreeDistance = 80f;
        [Tooltip("Size of a group of near trees (m), the unit of culling and detail level.")]
        public float NearCell = 32f;
        [Tooltip("Screen height below which a near group switches to solid pines.")]
        public float NearTreeLodHeight = 0.11f;

        /// <summary>The world in the scene (for the readout and tools).</summary>
        public static WorldGenerator Instance { get; private set; }
        void Awake() { Instance = this; }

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
        Material _riverMaterial;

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

        void OnDestroy() { foreach (var m in _owned) Kill(m); ReleaseLight(); ReleaseLife(); ReleaseGrassField(); ReleaseReflections(); if (_riverMaterial != null) Kill(_riverMaterial); }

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
            if (HasCourse) return FairwayWeight(x, z);
            var r = Recipe;
            float lx = 1f - Mathf.InverseLerp(r.LaneHalfWidth - 4f, r.LaneHalfWidth + 18f, Mathf.Abs(x));
            float lz = Mathf.InverseLerp(-40f, -18f, z) * (1f - Mathf.InverseLerp(r.LaneLength - 15f, r.LaneLength + 20f, z));
            return Mathf.Clamp01(lx) * Mathf.Clamp01(lz);
        }

        float Cliff(float d, float n, float x, float z)
        {
            if (d <= 0f) return 0f;
            float H = Recipe.WallHeight;
            float talus = Smooth(0f, 45f, d) * (22f + 18f * n);
            // Rubble on the talus slope.
            talus += (Fbm(x * 0.07f + 11f, z * 0.07f, 2) - 0.5f) * 7f * Smooth(5f, 30f, d);
            float wall = Smooth(30f, 75f, d) * H * (0.7f + 0.7f * n);
            // Buttresses and gullies down the face, and a broken skyline instead of one smooth curve.
            float rid = 1f - Mathf.Abs(2f * Fbm(x * 0.028f + 7f, z * 0.028f, 2) - 1f);
            wall *= 0.78f + 0.38f * rid;
            // Ledges: the face steps back every 24 metres or so (finer steps fall between the 6 m cells).
            float terr = wall / 24f, fl = Mathf.Floor(terr);
            wall = Mathf.Lerp(wall, (fl + Smooth(0.5f, 1f, terr - fl)) * 24f, 0.7f);
            return talus + wall + Mathf.Max(0f, d - 75f) * 0.6f;
        }

        float WallFootLeft(float z) => Recipe.ValleyHalfWidth * 0.95f + Fbm(z * 0.006f, 3.3f, 3) * 70f;
        float WallFootRight(float z) => Recipe.ValleyHalfWidth * 1.05f + Fbm(z * 0.006f, 8.1f, 3) * 70f;

        /// <summary>1 where the left granite stands, 0 in the gaps; it ends before the far end.</summary>
        public float WallMaskLeft(float z) => Smooth(0.30f, 0.56f, Fbm(z * 0.0045f + 3f, 1.7f, 2)) * (1f - Smooth(Recipe.ValleyLength * 0.55f, Recipe.ValleyLength * 0.85f, z)) * (1f - Smooth(-60f, -200f, z));
        public float WallMaskRight(float z) => Smooth(0.38f, 0.64f, Fbm(z * 0.006f + 9f, 4.2f, 2)) * (1f - Smooth(Recipe.ValleyLength * 0.4f, Recipe.ValleyLength * 0.7f, z)) * (1f - Smooth(-40f, -160f, z));
        public const float FarGroundY = -14f;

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
            float lane = Lane(x, z);
            h *= 1f - lane;
            // A gentle roll along the fairways, long and low, so a throw reads the ground; tees and
            // greens stay level.
            if (HasCourse && lane > 0f)
            {
                float roll = Mathf.Clamp(r.FairwayRoll, 0f, 2.5f);
                h += lane * (1f - Pad(x, z)) * roll * (Fbm(x * 0.022f + 11f, z * 0.022f + 5f, 2) - 0.5f) * 2.5f;
            }
            // Granite on the left in separate domes and walls with gaps between them, lower bluffs on
            // the right, and nothing closing the far end or behind you: the valley opens out to the
            // horizon, so it never feels like a ring of mountains.
            h += Cliff(-x - WallFootLeft(z), Fbm(x * 0.01f, z * 0.01f + 50f, 2), x, z) * WallMaskLeft(z);
            h += Cliff(x - WallFootRight(z), Fbm(x * 0.01f + 30f, z * 0.01f, 2), x, z) * 0.4f * WallMaskRight(z);
            h += Smooth(-150f, -260f, z) * 8f;
            float m = Mesa(x, z) * (1f - lane);
            h += m * (16f + 10f * Fbm(x * 0.05f, z * 0.05f, 2));
            h = Mathf.Max(h, -0.7f);  // the river sheet sits at -1: keep dry land above it
            if (HasRiver)
            {
                float dr = Mathf.Abs(x - RiverX(z));
                h -= 2.1f * (1f - Smooth(r.RiverWidth * 0.5f, r.RiverWidth * 1.2f, dr)) * (1f - Pad(x, z));
            }
            if (HasCourse) h = SculptCourse(x, z, h);
            h -= Smooth(r.ValleyLength * 0.6f, r.ValleyLength + 160f, z) * 11f;  // the land falls away ahead, toward the lake
            // The edge of the built land sinks to the far plain.
            float ex = Mathf.Abs(x) / MaxX, ez = z > 0f ? z / MaxZ : z / MinZ;
            h = Mathf.Lerp(h, FarGroundY, Smooth(0.82f, 1f, Mathf.Max(ex, ez)));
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
            float v = Fbm(x * 0.03f + 7f, z * 0.03f, 2);
            // No finer than about three ground cells: finer noise sampled once per vertex aliases into
            // long stripes across the meadows. The shader adds the fine variation.
            float v2 = Fbm(x * 0.045f, z * 0.045f + 3f, 2);
            Color c = Color.Lerp(r.GrassA, r.GrassB, v);
            c = Color.Lerp(c, new Color(0.60f, 0.62f, 0.26f), Smooth(0.62f, 0.78f, v2) * 0.6f);
            if (HasRiver)
            {
                float dr = Mathf.Abs(x - RiverX(z));
                c = Color.Lerp(c, new Color(0.18f, 0.40f, 0.15f), (1f - Smooth(8f, 30f, dr)) * 0.6f);
                c = Color.Lerp(c, new Color(0.58f, 0.53f, 0.42f), 1f - Smooth(r.RiverWidth * 0.6f, r.RiverWidth * 1.1f, dr));
            }
            c = AreaGround(c, x, z, slope);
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
            PrepareCourse();

            if (Root != null) Kill(Root.gameObject);
            foreach (var m in _owned) Kill(m);
            _owned.Clear();
            WaterfallSpots.Clear(); TreeSpots.Clear(); PerchSpots.Clear();
            Shapes.FoliageMaterial = FoliageMaterial;
            Root = new GameObject("Generated World").transform;
            Root.SetParent(Parent != null ? Parent : transform, false);
            PushCourseSpace();
            SetupSky();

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

            ChooseSun();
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

            yield return BuildCliffs(ground);
            yield return BakeLandMap();
            if (HasRiver) BuildWater();
            BuildHorizon();
            for (int a = 0; a < Recipe.Arches; a++)
            {
                float z = 45f + a * 55f + (float)_rnd.NextDouble() * 20f;
                float x = -(Recipe.LaneHalfWidth + 30f + (float)_rnd.NextDouble() * 40f) * (a % 2 == 0 ? 1f : -1f);
                if (HasCourse && Lane(x, z) > 0.01f) { x = (a % 2 == 0 ? -1f : 1f) * (Recipe.ValleyHalfWidth * 0.75f); z += 40f; }
                BuildArch(new Vector3(x, 0f, z), (float)_rnd.NextDouble() * 50f - 25f, 6.5f + (float)_rnd.NextDouble() * 3f, a);
                yield return null;
            }
            for (int w = 0; w < Recipe.Waterfalls; w++) { BuildWaterfall(w); yield return null; }
            Progress = 0.85f;
            yield return BuildForest();
            BuildBoulders();
            yield return BuildCourseAreas();
            BuildLife();
            yield return CaptureReflections();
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
            Shapes.SetMaterials(r, mesh, mat);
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
            // A ribbon of water down the river's trench, following the ground as it falls toward
            // the lake, so the river runs all the way out of the valley.
            // Five strips across, reaching under the banks, so the ground draws the shore line; the
            // depth (colour r) comes from the ground itself, for the shallows, foam and wet margin.
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            float half = Recipe.RiverWidth * 1.15f;
            float[] acrossAt = { -1f, -0.55f, 0f, 0.55f, 1f };
            int k = 0, w = acrossAt.Length;
            for (float z = MinZ * 0.8f; z <= MaxZ * 0.97f; z += 4f, k++)
            {
                float cx = RiverX(z);
                float slope = (RiverX(z + 1f) - RiverX(z - 1f)) * 0.5f;
                Vector3 across = new Vector3(1f, 0f, -slope).normalized;
                float y = HeightAt(cx, z) + 1.15f;
                Vector3 c = new Vector3(cx, y, z);
                float wHalf = half * (1f - Smooth(0.2f, 0.6f, Pad(cx, z)));
                if (wHalf < 0.2f) c.y -= 2f;
                // A hole with its own water (the turquoise river, the falls pool) keeps it: the valley river
                // passes underground there rather than flooding the sculpted ground.
                if (RiverHiddenAt(cx, z)) wHalf = 0f;
                if (wHalf < 0.2f) { c.y = HeightAt(cx, z) - 3f; }
                foreach (float a in acrossAt)
                {
                    Vector3 p = c + across * (wHalf * a);
                    verts.Add(p); norms.Add(Vector3.up);
                    float d = Mathf.Abs(a) > 0.99f ? 0f : ShoreDepth(p.x, p.z, y);
                    cols.Add(new Color(d, d, d, 1f));
                }
                if (k > 0)
                {
                    int b = (k - 1) * w, n2 = k * w;
                    for (int j = 0; j < w - 1; j++) tris.AddRange(new[] { b + j, n2 + j, b + j + 1, b + j + 1, n2 + j, n2 + j + 1 });
                }
            }
            var mesh = Own(new Mesh { name = "River" });
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            if (_riverMaterial == null && WaterMaterial != null && WaterMaterial.HasProperty("_Shore"))
            {
                _riverMaterial = new Material(WaterMaterial) { name = "River Water" };
                _riverMaterial.SetFloat("_Shore", 1f);
            }
            AddMesh("River", Root, mesh, _riverMaterial != null ? _riverMaterial : WaterMaterial, false, false);
        }

        /// <summary>
        /// Beyond the built land: a wide plain, a lake ahead where the river ends, and low hazy ranges
        /// far off with gaps between them, so the view opens to the horizon on every side.
        /// </summary>
        void BuildHorizon()
        {
            // Far plain: a big disc at the height the land's edges sink to.
            const int seg = 72, rings = 5;
            float[] radii = { 0f, 700f, 1100f, 1600f, 2200f, 2900f };
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            for (int r = 0; r <= rings; r++)
                for (int s = 0; s <= seg; s++)
                {
                    float a = s / (float)seg * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * radii[r], z = Mathf.Sin(a) * radii[r] + 250f;
                    v.Add(new Vector3(x, FarGroundY - 0.3f - r * 0.5f, z));
                    float n = Fbm(x * 0.002f, z * 0.002f, 3);
                    Color col = Color.Lerp(Recipe.GrassA * 0.9f, new Color(0.55f, 0.55f, 0.30f), n);
                    col.a = 1f;
                    c.Add(col);
                }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < seg; s++)
                {
                    int a = r * (seg + 1) + s, b = a + 1, d = a + seg + 1, e = d + 1;
                    t.Add(a); t.Add(b); t.Add(d); t.Add(b); t.Add(e); t.Add(d);
                }
            var plain = Own(new Mesh { name = "Far Plain" });
            plain.SetVertices(v); plain.SetColors(c); plain.SetTriangles(t, 0);
            plain.RecalculateNormals(); plain.RecalculateBounds();
            AddMesh("Far Plain", Root, plain, LandscapeMaterial, false, false);

            // The lake ahead, where the river runs out of the valley.
            var lake = Own(new Mesh { name = "Lake" });
            float ly = FarGroundY + 0.4f, lx = RiverX(MaxZ), lz0 = MaxZ * 0.86f, lz1 = MaxZ + 1300f;
            lake.vertices = new[] { new Vector3(lx - 900f, ly, lz0), new Vector3(lx + 900f, ly, lz0), new Vector3(lx + 1300f, ly, lz1), new Vector3(lx - 1300f, ly, lz1) };
            lake.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            lake.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            lake.RecalculateBounds();
            AddMesh("Lake", Root, lake, WaterMaterial, false, false);

            // Low ranges far away, in separate stretches with open sky between.
            var rv = new List<Vector3>(); var rc = new List<Color>(); var rt = new List<int>();
            int ranges = 5;
            for (int g = 0; g < ranges; g++)
            {
                float centre = (g / (float)ranges) * Mathf.PI * 2f + (float)_rnd.NextDouble() * 0.6f;
                float width = 0.35f + (float)_rnd.NextDouble() * 0.45f;   // radians of horizon
                float dist = 2000f + (float)_rnd.NextDouble() * 500f;
                float height = 70f + (float)_rnd.NextDouble() * 140f;
                const int cols = 48;
                int b0 = rv.Count;
                for (int i = 0; i <= cols; i++)
                {
                    float u = i / (float)cols;
                    float a = centre + (u - 0.5f) * width;
                    float profile = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(u * Mathf.PI)), 0.7f);
                    float n = Fbm(a * 9f + g * 7f, 2.5f, 4);
                    float top = FarGroundY + height * profile * (0.55f + 0.9f * n);
                    Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    Vector3 basePt = dir * dist + new Vector3(0f, FarGroundY - 2f, 250f);
                    rv.Add(basePt); rv.Add(new Vector3(basePt.x, top, basePt.z) - dir * 60f);
                    Color low = Color.Lerp(Recipe.Granite, Recipe.GrassA, 0.4f) * 0.8f; low.a = 0.8f;
                    Color high = Recipe.Granite * 0.95f; high.a = 1f;
                    rc.Add(low); rc.Add(high);
                    if (i > 0) { int k2 = b0 + i * 2; rt.AddRange(new[] { k2 - 2, k2 - 1, k2, k2 - 1, k2 + 1, k2 }); }
                }
            }
            var ridge = Own(new Mesh { name = "Far Ranges" });
            ridge.SetVertices(rv); ridge.SetColors(rc); ridge.SetTriangles(rt, 0);
            ridge.RecalculateNormals(); ridge.RecalculateBounds();
            AddMesh("Far Ranges", Root, ridge, LandscapeMaterial, false, false);
        }

        // ------------------------------------------------------------------ features

        void BuildArch(Vector3 at, float yaw, float span, int index)
        {
            var mesh = Own(Shapes.Arch(_rnd.Next(), span, 1f, Recipe.Sandstone));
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
            // Only where a wall stands (the walls have gaps now).
            for (int tries = 0; tries < 30; tries++)
            {
                float zc = Mathf.Lerp(60f, Recipe.ValleyLength * 0.5f, (float)_rnd.NextDouble());
                bool lc = tries < 20 ? left : !left;
                if ((lc ? WallMaskLeft(zc) : WallMaskRight(zc)) > 0.9f) { z = zc; left = lc; break; }
            }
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
                // The mist in front of the falls that a rainbow can appear in (Rainbow.shader places it).
                const int seg = 32;
                var rv = new List<Vector3>(); var ruv = new List<Vector2>(); var rt = new List<int>();
                float R = 30f, band = 24f;   // a broad veil of mist: the shader puts the bow where the sun allows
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
            // Near the holes the trees are real branches and needle sprays; farther off (and as each
            // near group's distant level of detail) the solid pines stand in.
            var real = new Mesh[Mathf.Max(1, NearTreeVariants)];
            for (int i = 0; i < real.Length; i++) real[i] = Own(Shapes.ConiferReal(Recipe.Seed * 37 + i, 0.85f + 0.3f * (i % 3) / 2f));
            Debug.Log($"[DISX] Near conifer: {real[0].triangles.Length / 3} triangles each, {real.Length} kinds");
            var near = new Dictionary<Vector2Int, (List<CombineInstance> bark, List<CombineInstance> leaves, List<CombineInstance> solid)>();
            var trunks = new GameObject("Tree trunks").transform; trunks.SetParent(parent, false);
            var combine = new List<CombineInstance>();
            int placed = 0, batch = 0, target = Mathf.RoundToInt(MaxPines * Mathf.Clamp01(Recipe.Forest * 1.6f));
            float lx0 = -WallFootLeft(0f) + 15f, lx1 = WallFootRight(0f) - 15f;
            for (int i = 0; i < target * 6 && placed < target; i++)
            {
                float x = Mathf.Lerp(lx0, lx1, (float)_rnd.NextDouble());
                float z = Mathf.Lerp(-120f, Recipe.ValleyLength - 20f, (float)_rnd.NextDouble());
                // Half the trees go beside the holes, in thick stands from just off the lane outward.
                bool besideHole = HasCourse && (i & 1) == 0;
                if (besideHole)
                {
                    var hh = Course.Holes[_rnd.Next(Course.Holes.Count)];
                    Vector2 q = Vector2.Lerp(hh.Tee, hh.Basket, Mathf.Lerp(-0.15f, 1.15f, (float)_rnd.NextDouble()))
                        + new Vector2(hh.Direction.y, -hh.Direction.x) * ((_rnd.NextDouble() < 0.5 ? -1f : 1f) * Mathf.Lerp(Course.FairwayHalfWidth + 9f, 70f, Mathf.Pow((float)_rnd.NextDouble(), 1.6f)));
                    x = q.x; z = q.y;
                }
                if (Lane(x, z) > 0.05f || Mesa(x, z) > 0.05f) continue;
                if (HasRiver && Mathf.Abs(x - RiverX(z)) < Recipe.RiverWidth * 1.3f) continue;
                if (HasCourse ? !PinesAllowed(x, z) : (Mathf.Abs(x) < Recipe.LaneHalfWidth + 4f && z < Recipe.LaneLength + 30f && z > -30f)) continue;
                float h = HeightAt(x, z);
                if (HeightAt(x + 3f, z) - HeightAt(x - 3f, z) > 2.5f || HeightAt(x, z + 3f) - HeightAt(x, z - 3f) > 2.5f) continue;
                if (Fbm(x * 0.02f + 70f, z * 0.02f, 3) < (besideHole ? 0.42f : 0.62f) - Recipe.Forest * 0.25f) continue;  // groves, not an even scatter
                float s = 1.2f + (float)_rnd.NextDouble() * 1.6f;
                float yaw = (float)_rnd.NextDouble() * 360f, stretch = 0.9f + 0.3f * (float)_rnd.NextDouble();
                var m = Matrix4x4.TRS(new Vector3(x, h - 0.2f, z), Quaternion.Euler(0f, yaw, 0f), new Vector3(s, s * stretch, s));
                bool isNear = HasCourse && Course.Nearest(x, z, out float dHole, out _) != null && dHole < NearTreeDistance;
                if (isNear)
                {
                    // The solid pines are about 1.2 times the real ones' size at the same scale.
                    float rs = s * 1.1f;
                    var mr = Matrix4x4.TRS(new Vector3(x, h - 0.1f, z), Quaternion.Euler(0f, yaw, 0f), new Vector3(rs, rs * stretch, rs));
                    var key = new Vector2Int(Mathf.FloorToInt(x / NearCell), Mathf.FloorToInt(z / NearCell));
                    if (!near.TryGetValue(key, out var cell)) { cell = (new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>()); near[key] = cell; }
                    var mesh = real[placed % real.Length];
                    cell.bark.Add(new CombineInstance { mesh = mesh, subMeshIndex = 0, transform = mr });
                    cell.leaves.Add(new CombineInstance { mesh = mesh, subMeshIndex = 1, transform = mr });
                    cell.solid.Add(new CombineInstance { mesh = variants[placed % variants.Length], transform = m });
                    // A disc that hits the trunk stops there.
                    var tc = new GameObject("Trunk").AddComponent<CapsuleCollider>();
                    tc.transform.SetParent(trunks, false);
                    tc.transform.localPosition = new Vector3(x, h, z);
                    tc.radius = 0.28f * rs; tc.height = 9f * rs * stretch; tc.center = new Vector3(0f, tc.height * 0.5f, 0f);
                    PerchSpots.Add(new Vector4(x, h, z, 0.28f * rs));
                }
                else combine.Add(new CombineInstance { mesh = variants[placed % variants.Length], transform = m });
                if (placed % 7 == 0) TreeSpots.Add(new Vector3(x, h + 6f * s, z));
                placed++;
                if (combine.Count >= 60) { FlushForest(parent, combine, batch++); yield return null; }
            }
            if (combine.Count > 0) FlushForest(parent, combine, batch++);
            int cells = 0, nearTrees = 0;
            foreach (var kv in near)
            {
                var cell = kv.Value;
                nearTrees += cell.solid.Count;
                var go = new GameObject("Near trees " + kv.Key);
                go.transform.SetParent(parent, false);
                Mesh Combined(string n, List<CombineInstance> list)
                {
                    var mesh = Own(new Mesh { name = n, indexFormat = IndexFormat.UInt32 });
                    mesh.CombineMeshes(list.ToArray(), true, true);
                    mesh.RecalculateBounds();
                    return mesh;
                }
                var bark = AddMesh("Bark", go.transform, Combined("Near bark", cell.bark), LandscapeMaterial, false);
                var leaves = AddMesh("Needles", go.transform, Combined("Near needles", cell.leaves), FoliageMaterial != null ? FoliageMaterial : LandscapeMaterial, false);
                var solid = AddMesh("Far", go.transform, Combined("Near solid", cell.solid), LandscapeMaterial, false);
                var lod = go.AddComponent<LODGroup>();
                lod.SetLODs(new[]
                {
                    new LOD(NearTreeLodHeight, new Renderer[] { bark.GetComponent<Renderer>(), leaves.GetComponent<Renderer>() }),
                    new LOD(0.004f, new Renderer[] { solid.GetComponent<Renderer>() }),
                });
                // The needles dissolve in and out (Foliage shader, alpha-to-coverage) instead of popping.
                lod.fadeMode = LODFadeMode.CrossFade; lod.animateCrossFading = true;
                lod.RecalculateBounds();
                if (++cells % 6 == 0) yield return null;
            }
            Debug.Log($"[DISX] Forest: {placed} pines, {nearTrees} of them branch-and-needle trees in {cells} groups");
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
                if (Lane(x, z) > 0.05f) continue;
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
