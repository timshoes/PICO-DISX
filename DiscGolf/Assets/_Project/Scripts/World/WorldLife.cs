using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.World
{
    /// <summary>
    /// Rare life in the landscape (Tim: "the random butterfly or flock of birds that fly by. a squirrel
    /// in a tree or a rabbit that pops his head out a hole"). Butterflies drift over the flower drifts
    /// near the player; now and then a flock of birds crosses the sky, a squirrel sits at the foot of a
    /// pine and runs up it, or a rabbit looks out of its hole beside the fairway and ducks back down.
    /// Pollen hangs in the air and glints when the sun is behind it. All of it is made here in code,
    /// none of it has colliders, so play is untouched. How often it happens is a recipe setting.
    /// </summary>
    public partial class WorldGenerator
    {
        [Header("Life")]
        public Material CritterMaterial;
        [Tooltip("Butterflies near the player at once (set per device tier).")]
        public int LifeButterflies = 6;
        [Tooltip("Birds in a passing flock (set per device tier).")]
        public int LifeBirds = 9;
        [Tooltip("Pollen motes around the player (set per device tier).")]
        public int LifePollen = 50;
        /// <summary>Trunks near the holes a squirrel can sit at: x, ground y, z, trunk radius.</summary>
        public readonly List<Vector4> PerchSpots = new List<Vector4>();

        sealed class Flier { public Transform T; public Vector3 Anchor, Target, Vel; public float Phase, Retarget; }
        readonly List<Flier> _flies = new List<Flier>();
        readonly List<Transform> _flock = new List<Transform>();
        readonly List<Vector3> _flockOffset = new List<Vector3>();
        Transform _life, _rabbit, _rabbitHole, _squirrel;
        ParticleSystem _pollen;
        Material _pollenMat;
        System.Random _lifeRnd;
        Vector3 _flockPos, _flockDir, _squirrelBase, _squirrelOut;
        float _flockWait, _rabbitWait, _squirrelWait, _rabbitT, _squirrelT, _squirrelRadius;
        int _rabbitState, _squirrelState;   // 0 hidden, then the steps of each little scene

        float LR() => (float)_lifeRnd.NextDouble();
        float Every(float min, float max) => Mathf.Lerp(min, max, LR()) / Mathf.Lerp(0.35f, 2f, Recipe.Wildlife);

        void ReleaseLife()
        {
            if (_pollenMat != null) { if (Application.isPlaying) Destroy(_pollenMat); else DestroyImmediate(_pollenMat); }
            _pollenMat = null; _rabbitState = 0; _squirrelState = 0;
            _flies.Clear(); _flock.Clear(); _flockOffset.Clear();
            _life = null; _rabbit = null; _rabbitHole = null; _squirrel = null; _pollen = null;
        }

        void BuildLife()
        {
            ReleaseLife();
            Recipe.ClampLife();
            _lifeRnd = new System.Random(Recipe.Seed * 7919 + 17);
            if (CritterMaterial == null || Recipe.Wildlife <= 0f && Recipe.Pollen <= 0f) return;
            _life = new GameObject("Life").transform;
            _life.SetParent(Root, false);
            if (Recipe.Wildlife > 0f)
            {
                var butterflyColours = new[]
                {
                    new Color(0.95f, 0.48f, 0.08f), new Color(0.96f, 0.95f, 0.88f), new Color(0.98f, 0.86f, 0.30f),
                    new Color(0.42f, 0.62f, 0.95f), new Color(0.95f, 0.60f, 0.20f), new Color(0.90f, 0.92f, 0.80f),
                };
                for (int i = 0; i < LifeButterflies; i++)
                {
                    var go = Critter("Butterfly", Butterfly(butterflyColours[i % butterflyColours.Length], 9f + LR() * 4f, LR() * 6.28f));
                    go.SetActive(false);
                    _flies.Add(new Flier { T = go.transform, Phase = LR() * 10f });
                }
                for (int i = 0; i < LifeBirds; i++)
                {
                    var go = Critter("Bird", Bird(4.2f + LR() * 1.2f, LR() * 6.28f));
                    go.SetActive(false);
                    _flock.Add(go.transform);
                    int row = (i + 1) / 2; float side = i == 0 ? 0f : (i % 2 == 0 ? 1f : -1f);
                    _flockOffset.Add(new Vector3(side * row * 2.2f + (LR() - 0.5f), (LR() - 0.5f) * 1.5f, -row * 2.4f + (LR() - 0.5f)));
                }
                _rabbit = Critter("Rabbit", Rabbit()).transform;
                _rabbitHole = Critter("Rabbit Hole", Burrow()).transform;
                _rabbit.gameObject.SetActive(false); _rabbitHole.gameObject.SetActive(false);
                _squirrel = Critter("Squirrel", Squirrel()).transform;
                _squirrel.gameObject.SetActive(false);
                _flockWait = Every(20f, 50f); _rabbitWait = Every(40f, 90f); _squirrelWait = Every(30f, 80f);
            }
            if (Recipe.Pollen > 0f && MistMaterial != null && LifePollen > 0) BuildPollen();
            Debug.Log($"[DISX] Life: {_flies.Count} butterflies, flock of {_flock.Count}, rabbit, squirrel ({PerchSpots.Count} trunks), {(_pollen != null ? LifePollen : 0)} pollen motes, wildlife {Recipe.Wildlife:0.00}");
        }

        GameObject Critter(string name, Mesh mesh)
        {
            var go = AddMesh(name, _life, Own(mesh), CritterMaterial, false, false);
            go.GetComponent<MeshRenderer>().lightProbeUsage = LightProbeUsage.Off;
            return go;
        }

        void BuildPollen()
        {
            var go = new GameObject("Pollen");
            go.transform.SetParent(_life, false);
            _pollen = go.AddComponent<ParticleSystem>();
            _pollen.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _pollen.main;
            main.loop = true; main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.026f);
            main.startColor = new Color(1f, 0.96f, 0.82f, 0.55f);
            main.maxParticles = LifePollen;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.002f;
            var em = _pollen.emission; em.rateOverTime = LifePollen / 9f * Recipe.Pollen * 2f;
            var shape = _pollen.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(14f, 3.5f, 14f);
            var noise = _pollen.noise; noise.enabled = true; noise.strength = 0.06f; noise.frequency = 0.25f; noise.quality = ParticleSystemNoiseQuality.Low;
            var col = _pollen.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            _pollenMat = new Material(MistMaterial) { name = "Pollen" };
            if (_pollenMat.HasProperty("_Near")) _pollenMat.SetFloat("_Near", 0.35f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _pollenMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            _pollen.Play();
        }

        // ---- Every frame ----

        void TickLife()
        {
            if (_life == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (_pollen != null) _pollen.transform.position = eye + fwd * 3f;
            if (Recipe.Wildlife <= 0f) return;
            TickButterflies(eye, fwd, dt);
            TickFlock(eye, fwd, dt);
            TickRabbit(eye, fwd, dt);
            TickSquirrel(eye, fwd, dt);
        }

        bool FlowerSpot(Vector3 eye, Vector3 fwd, out Vector3 spot)
        {
            for (int k = 0; k < 10; k++)
            {
                float a = (LR() - 0.5f) * 2.4f, d = Mathf.Lerp(3.5f, 16f, LR());
                Vector3 dir = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f) * fwd;
                float x = eye.x + dir.x * d, z = eye.z + dir.z * d;
                if (InWater(x, z)) continue;
                if (FlowerDrift(x, z) < 0.25f && k < 7) continue;
                spot = new Vector3(x, HeightAt(x, z) + 0.5f + LR() * 0.8f, z);
                return true;
            }
            spot = default;
            return false;
        }

        void TickButterflies(Vector3 eye, Vector3 fwd, float dt)
        {
            float t = Time.time;
            foreach (var f in _flies)
            {
                bool on = f.T.gameObject.activeSelf;
                if (!on || (f.T.position - eye).sqrMagnitude > 30f * 30f)
                {
                    // Only a few at a time, in the open near flowers; the rest wait out of sight.
                    if (on) f.T.gameObject.SetActive(false);
                    if (LR() > dt * 0.25f * (0.4f + Recipe.Wildlife)) continue;
                    if (!FlowerSpot(eye, fwd, out f.Anchor)) continue;
                    f.T.position = f.Anchor + new Vector3(LR() - 0.5f, 0f, LR() - 0.5f) * 2f;
                    f.Target = f.Anchor; f.Vel = Vector3.zero; f.Retarget = 0f;
                    f.T.gameObject.SetActive(true);
                }
                f.Retarget -= dt;
                if (f.Retarget <= 0f)
                {
                    f.Retarget = 0.5f + LR() * 1.2f;
                    if (LR() < 0.08f && FlowerSpot(eye, fwd, out Vector3 next)) f.Anchor = next;   // wander on
                    f.Target = f.Anchor + new Vector3(LR() - 0.5f, (LR() - 0.4f) * 0.6f, LR() - 0.5f) * 3f;
                    float floor = HeightAt(f.Target.x, f.Target.z) + 0.25f;
                    if (f.Target.y < floor) f.Target.y = floor;
                }
                Vector3 steer = (f.Target - f.T.position) * 2.2f - f.Vel;
                f.Vel += steer * dt * 2.5f;
                f.Vel.y += Mathf.Sin(t * 7f + f.Phase) * dt * 2.2f;   // the bobbing, fluttering line
                if (f.Vel.magnitude > 1.6f) f.Vel = f.Vel.normalized * 1.6f;
                f.T.position += f.Vel * dt;
                Vector3 flat = new Vector3(f.Vel.x, 0f, f.Vel.z);
                if (flat.sqrMagnitude > 0.01f) f.T.rotation = Quaternion.Slerp(f.T.rotation, Quaternion.LookRotation(flat.normalized), dt * 6f);
            }
        }

        void TickFlock(Vector3 eye, Vector3 fwd, float dt)
        {
            if (_flock.Count == 0) return;
            bool flying = _flock[0].gameObject.activeSelf;
            if (!flying)
            {
                _flockWait -= dt;
                if (_flockWait > 0f) return;
                // Enter far off to one side, cross the sky ahead of the player, leave on the other.
                Vector3 side = new Vector3(fwd.z, 0f, -fwd.x) * (LR() < 0.5f ? 1f : -1f);
                Vector3 mid = eye + fwd * Mathf.Lerp(40f, 90f, LR());
                _flockDir = (-side + fwd * (LR() - 0.5f) * 0.6f).normalized;
                _flockPos = mid - _flockDir * 220f;
                _flockPos.y = Mathf.Max(eye.y, HeightAt(mid.x, mid.z)) + Mathf.Lerp(22f, 40f, LR());
                foreach (var b in _flock) b.gameObject.SetActive(true);
                flying = true;
            }
            _flockPos += _flockDir * 10f * dt;
            float tt = Time.time;
            var rot = Quaternion.LookRotation(_flockDir);
            for (int i = 0; i < _flock.Count; i++)
            {
                Vector3 o = _flockOffset[i] + new Vector3(Mathf.Sin(tt * 0.7f + i), Mathf.Sin(tt * 0.9f + i * 1.3f) * 0.6f, Mathf.Sin(tt * 0.5f + i * 0.7f)) * 0.6f;
                _flock[i].SetPositionAndRotation(_flockPos + rot * o, rot);
            }
            if (Vector3.Dot(_flockPos - eye, _flockDir) > 260f)
            {
                foreach (var b in _flock) b.gameObject.SetActive(false);
                _flockWait = Every(45f, 110f);
            }
        }

        void TickRabbit(Vector3 eye, Vector3 fwd, float dt)
        {
            if (_rabbit == null) return;
            if (_rabbitState == 0)
            {
                _rabbitWait -= dt;
                if (_rabbitWait > 0f) return;
                // A hole in the grass to the side of where the player is looking, off the fairway.
                for (int k = 0; k < 12; k++)
                {
                    float a = (LR() - 0.5f) * 1.6f, d = Mathf.Lerp(9f, 22f, LR());
                    Vector3 dir = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f) * fwd;
                    float x = eye.x + dir.x * d, z = eye.z + dir.z * d;
                    if (InWater(x, z) || Lane(x, z) > 0.2f) continue;
                    float y = HeightAt(x, z);
                    if (Mathf.Abs(HeightAt(x + 0.5f, z) - y) > 0.25f || Mathf.Abs(HeightAt(x, z + 0.5f) - y) > 0.25f) continue;   // not on a slope
                    _rabbitHole.position = new Vector3(x, y + 0.01f, z);
                    _rabbitHole.rotation = Quaternion.Euler(0f, LR() * 360f, 0f);
                    Vector3 look = eye - _rabbitHole.position; look.y = 0f;
                    _rabbit.rotation = Quaternion.LookRotation(look.normalized) * Quaternion.Euler(0f, (LR() - 0.5f) * 70f, 0f);
                    _rabbitHole.gameObject.SetActive(true);
                    _rabbit.gameObject.SetActive(true);
                    _rabbitState = 1; _rabbitT = 0f;
                    break;
                }
                if (_rabbitState == 0) { _rabbitWait = 5f; return; }
            }
            _rabbitT += dt;
            float up;   // how far out of the hole: 0 hidden, 0.6 head out, 1 sitting up on the rim
            switch (_rabbitState)
            {
                case 1: up = Mathf.SmoothStep(0f, 0.6f, _rabbitT / 0.5f); if (_rabbitT > 2.2f) { _rabbitState = 2; _rabbitT = 0f; } break;   // head out, ears up
                case 2: up = Mathf.SmoothStep(0.6f, 1f, _rabbitT / 0.4f); if (_rabbitT > 3.5f) { _rabbitState = 3; _rabbitT = 0f; } break;  // sits up, looks round
                case 3: up = Mathf.SmoothStep(1f, 0f, _rabbitT / 0.25f); if (_rabbitT > 1.5f) { _rabbitState = 4; } break;                    // ducks back in
                default:
                    up = 0f;
                    _rabbit.gameObject.SetActive(false);
                    if ((_rabbitHole.position - eye).sqrMagnitude > 40f * 40f) { _rabbitHole.gameObject.SetActive(false); _rabbitState = 0; _rabbitWait = Every(70f, 160f); }
                    else if (_rabbitT > 30f) { _rabbitState = 0; _rabbitWait = Every(70f, 160f); _rabbitHole.gameObject.SetActive(false); }
                    break;
            }
            if (_rabbitState == 2) _rabbit.rotation *= Quaternion.Euler(0f, Mathf.Sin(_rabbitT * 2.3f) * 25f * dt, 0f);
            _rabbit.position = _rabbitHole.position + Vector3.up * Mathf.Lerp(-0.3f, 0f, up);
        }

        void TickSquirrel(Vector3 eye, Vector3 fwd, float dt)
        {
            if (_squirrel == null || PerchSpots.Count == 0) return;
            if (_squirrelState == 0)
            {
                _squirrelWait -= dt;
                if (_squirrelWait > 0f) return;
                // The trunk nearest the middle of the view, 8 to 30 m away.
                float best = -1f; Vector4 pick = default;
                foreach (var p in PerchSpots)
                {
                    Vector3 to = new Vector3(p.x - eye.x, 0f, p.z - eye.z);
                    float d = to.magnitude;
                    if (d < 8f || d > 30f) continue;
                    float c = Vector3.Dot(to / d, fwd);
                    if (c > 0.75f && c > best) { best = c; pick = p; }
                }
                if (best < 0f) { _squirrelWait = 6f; return; }
                _squirrelBase = new Vector3(pick.x, pick.y, pick.z);
                _squirrelRadius = pick.w;
                Vector3 outDir = new Vector3(eye.x - pick.x, 0f, eye.z - pick.z).normalized;
                outDir = Quaternion.Euler(0f, (LR() - 0.5f) * 80f, 0f) * outDir;
                _squirrelOut = outDir;
                _squirrelState = 1; _squirrelT = 0f;
                _squirrel.gameObject.SetActive(true);
            }
            _squirrelT += dt;
            Vector3 o = _squirrelOut;
            switch (_squirrelState)
            {
                case 1:   // sitting up at the foot of the trunk, tail curled, looking about
                {
                    Vector3 p = _squirrelBase + o * (_squirrelRadius + 0.35f);
                    p.y = HeightAt(p.x, p.z);
                    _squirrel.position = p;
                    _squirrel.rotation = Quaternion.LookRotation(o) * Quaternion.Euler(0f, Mathf.Sin(_squirrelT * 3f) * 30f, 0f);
                    if (_squirrelT > 4f) { _squirrelState = 2; _squirrelT = 0f; }
                    break;
                }
                case 2:   // a dash to the trunk and straight up it, belly to the bark
                {
                    float k = Mathf.Clamp01(_squirrelT / 1.6f);
                    float r = _squirrelRadius * Mathf.Lerp(1f, 0.8f, k) + 0.05f;
                    Vector3 p = _squirrelBase + o * r;
                    p.y = _squirrelBase.y + Mathf.Lerp(0.15f, 6.5f, k * k);
                    _squirrel.position = p;
                    _squirrel.rotation = Quaternion.LookRotation(Vector3.up, o);
                    if (k >= 1f) { _squirrelState = 3; _squirrelT = 0f; }
                    break;
                }
                default:  // gone into the branches
                    _squirrel.gameObject.SetActive(false);
                    _squirrelState = 0; _squirrelWait = Every(60f, 140f);
                    break;
            }
        }

        /// <summary>Snapshots only: put each animal in front of a camera so the review pictures show them.</summary>
        public void StageLifeForPicture(Vector3 eye, Vector3 forward, bool show)
        {
            if (_life == null) return;
            Vector3 fwd = new Vector3(forward.x, 0f, forward.z).normalized;
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            foreach (var f in _flies) f.T.gameObject.SetActive(false);
            foreach (var b in _flock) b.gameObject.SetActive(false);
            if (_rabbit != null) { _rabbit.gameObject.SetActive(false); _rabbitHole.gameObject.SetActive(false); }
            if (_squirrel != null) _squirrel.gameObject.SetActive(false);
            if (!show) return;
            for (int i = 0; i < Mathf.Min(3, _flies.Count); i++)
            {
                Vector3 p = eye + fwd * (1.1f + i * 0.5f) + right * (i - 1) * 0.35f;
                p.y = eye.y - 0.45f - i * 0.15f;
                _flies[i].T.SetPositionAndRotation(p, Quaternion.LookRotation(Quaternion.Euler(0f, 40f * (i - 1), 0f) * fwd));
                _flies[i].T.gameObject.SetActive(true);
            }
            var rot = Quaternion.LookRotation((fwd - right * 0.5f).normalized);
            Vector3 c = eye + fwd * 38f + right * 6f + Vector3.up * 14f;
            for (int i = 0; i < _flock.Count; i++) { _flock[i].SetPositionAndRotation(c + rot * _flockOffset[i] * 1.2f, rot); _flock[i].gameObject.SetActive(true); }
            if (_rabbit != null)
            {
                Vector3 h = eye + fwd * 3.6f - right * 0.9f; h.y = HeightAt(h.x, h.z) + 0.01f;
                _rabbitHole.SetPositionAndRotation(h, Quaternion.identity);
                _rabbit.SetPositionAndRotation(h, Quaternion.LookRotation(-fwd + right * 0.5f));
                _rabbit.gameObject.SetActive(true); _rabbitHole.gameObject.SetActive(true);
            }
            if (_squirrel != null)
            {
                Vector3 s = eye + fwd * 3.0f + right * 0.8f; s.y = HeightAt(s.x, s.z);
                _squirrel.SetPositionAndRotation(s, Quaternion.LookRotation(-fwd - right * 0.6f));
                _squirrel.gameObject.SetActive(true);
            }
        }

        // ---- The animals' shapes (metres, facing +z) ----

        static void Blob(List<Vector3> v, List<Vector3> n, List<Color> c, List<Vector2> uv, List<int> t, Vector3 at, Vector3 r, Color col, int seg = 7, int rings = 5)
        {
            int start = v.Count;
            for (int j = 0; j <= rings; j++)
            {
                float lat = Mathf.Lerp(-Mathf.PI / 2f, Mathf.PI / 2f, j / (float)rings);
                for (int i = 0; i <= seg; i++)
                {
                    float lon = i / (float)seg * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    v.Add(at + Vector3.Scale(d, r));
                    n.Add(new Vector3(d.x / r.x, d.y / r.y, d.z / r.z).normalized);
                    var cc = col * Mathf.Lerp(0.85f, 1.08f, d.y * 0.5f + 0.5f); cc.a = 0f; c.Add(cc);
                    uv.Add(Vector2.zero);
                }
            }
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < seg; i++)
                {
                    int a = start + j * (seg + 1) + i, b = a + seg + 1;
                    t.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
        }

        static Mesh Make(string name, List<Vector3> v, List<Vector3> n, List<Color> c, List<Vector2> uv, List<int> t)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            m.bounds = new Bounds(m.bounds.center, m.bounds.size + Vector3.one * 0.3f);   // room for the wings
            return m;
        }

        static void Wing(List<Vector3> v, List<Vector3> n, List<Color> c, List<Vector2> uv, List<int> t, Vector3[] pts, Color col, float speed, float phase, float flap)
        {
            int s = v.Count;
            foreach (var p in pts)
            {
                v.Add(p); n.Add(Vector3.up);
                var cc = col; cc.a = Mathf.Abs(p.x) > 0.001f ? flap : 0.001f; c.Add(cc);
                uv.Add(new Vector2(speed, phase));
            }
            for (int i = 1; i + 1 < pts.Length; i++) t.AddRange(new[] { s, s + i, s + i + 1 });
        }

        static Mesh Butterfly(Color col, float speed, float phase)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var t = new List<int>();
            var dark = col * 0.35f;
            for (int sd = -1; sd <= 1; sd += 2)
            {
                // Forewing (with a dark tip) and hindwing, each a fan from the body.
                Wing(v, n, c, uv, t, new[] { new Vector3(0f, 0f, 0.008f), new Vector3(sd * 0.018f, 0f, 0.026f), new Vector3(sd * 0.042f, 0f, 0.030f), new Vector3(sd * 0.048f, 0f, 0.012f), new Vector3(sd * 0.030f, 0f, -0.004f), new Vector3(0f, 0f, -0.002f) }, col, speed, phase, 1f);
                Wing(v, n, c, uv, t, new[] { new Vector3(sd * 0.040f, 0.0005f, 0.028f), new Vector3(sd * 0.048f, 0.0005f, 0.026f), new Vector3(sd * 0.050f, 0.0005f, 0.014f), new Vector3(sd * 0.044f, 0.0005f, 0.020f) }, dark, speed, phase, 1f);
                Wing(v, n, c, uv, t, new[] { new Vector3(0f, -0.001f, -0.002f), new Vector3(sd * 0.030f, -0.001f, -0.004f), new Vector3(sd * 0.034f, -0.001f, -0.020f), new Vector3(sd * 0.016f, -0.001f, -0.034f), new Vector3(0f, -0.001f, -0.012f) }, col * 0.9f, speed, phase, 1f);
            }
            Blob(v, n, c, uv, t, new Vector3(0f, 0f, -0.004f), new Vector3(0.0035f, 0.0035f, 0.02f), new Color(0.08f, 0.07f, 0.06f), 5, 3);
            return Make("Butterfly", v, n, c, uv, t);
        }

        static Mesh Bird(float speed, float phase)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var t = new List<int>();
            var col = new Color(0.10f, 0.09f, 0.085f);
            for (int sd = -1; sd <= 1; sd += 2)
                Wing(v, n, c, uv, t, new[] { new Vector3(sd * 0.03f, 0f, 0.07f), new Vector3(sd * 0.20f, 0f, 0.06f), new Vector3(sd * 0.40f, 0f, -0.02f), new Vector3(sd * 0.22f, 0f, -0.04f), new Vector3(sd * 0.03f, 0f, -0.06f) }, col, speed, phase, 0.75f);
            Blob(v, n, c, uv, t, Vector3.zero, new Vector3(0.045f, 0.04f, 0.15f), col, 5, 3);
            Wing(v, n, c, uv, t, new[] { new Vector3(0f, 0f, -0.12f), new Vector3(0.05f, 0f, -0.24f), new Vector3(-0.05f, 0f, -0.24f) }, col, 0f, 0f, 0f);   // tail
            return Make("Bird", v, n, c, uv, t);
        }

        static Mesh Rabbit()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var t = new List<int>();
            var fur = new Color(0.46f, 0.38f, 0.28f); var pale = new Color(0.80f, 0.76f, 0.68f);
            Blob(v, n, c, uv, t, new Vector3(0f, 0.11f, -0.03f), new Vector3(0.075f, 0.10f, 0.085f), fur);
            Blob(v, n, c, uv, t, new Vector3(0f, 0.22f, 0.04f), new Vector3(0.048f, 0.046f, 0.058f), fur);
            Blob(v, n, c, uv, t, new Vector3(0f, 0.205f, 0.095f), new Vector3(0.012f, 0.012f, 0.01f), new Color(0.2f, 0.14f, 0.12f), 5, 3);   // nose
            for (int sd = -1; sd <= 1; sd += 2)
            {
                Blob(v, n, c, uv, t, new Vector3(sd * 0.022f, 0.30f, 0.02f), new Vector3(0.012f, 0.06f, 0.022f), fur * 0.95f, 5, 4);
                Blob(v, n, c, uv, t, new Vector3(sd * 0.03f, 0.235f, 0.075f), new Vector3(0.008f, 0.008f, 0.008f), new Color(0.03f, 0.03f, 0.03f), 4, 3);   // eye
            }
            Blob(v, n, c, uv, t, new Vector3(0f, 0.14f, 0.03f), new Vector3(0.05f, 0.06f, 0.04f), pale, 6, 4);   // chest
            Blob(v, n, c, uv, t, new Vector3(0f, 0.06f, -0.12f), new Vector3(0.025f, 0.025f, 0.025f), new Color(0.92f, 0.9f, 0.86f), 5, 3);   // tail
            return Make("Rabbit", v, n, c, uv, t);
        }

        static Mesh Burrow()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var t = new List<int>();
            var soil = new Color(0.30f, 0.22f, 0.15f);
            // The dark mouth of the hole, with a low lip of thrown-out earth around it.
            Blob(v, n, c, uv, t, new Vector3(0f, -0.01f, 0f), new Vector3(0.13f, 0.012f, 0.11f), new Color(0.025f, 0.02f, 0.015f), 9, 3);
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2f + 0.3f;
                Blob(v, n, c, uv, t, new Vector3(Mathf.Cos(a) * 0.17f, -0.01f, Mathf.Sin(a) * 0.15f), new Vector3(0.07f, 0.035f, 0.06f), soil * (0.85f + 0.1f * (i % 3)), 6, 3);
            }
            return Make("Burrow", v, n, c, uv, t);
        }

        static Mesh Squirrel()
        {
            // A red squirrel sitting up: haunches, a slim chest, forepaws held together, a pointed
            // head with tufted ears and a bright eye, and a full tail curled up the back, paler at
            // the edges. About 30 cm to the tip of the tail, so it reads from a few metres away.
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var t = new List<int>();
            var fur = new Color(0.50f, 0.27f, 0.12f); var dark = new Color(0.30f, 0.16f, 0.08f); var pale = new Color(0.86f, 0.78f, 0.64f);
            void B(float x, float y, float z, float rx, float ry, float rz, Color col, int seg = 7, int rings = 5) =>
                Blob(v, n, c, uv, t, new Vector3(x, y, z) * 1.15f, new Vector3(rx, ry, rz) * 1.15f, col, seg, rings);
            B(0f, 0.045f, -0.01f, 0.05f, 0.045f, 0.055f, fur);                 // haunches
            B(0f, 0.10f, 0.012f, 0.036f, 0.058f, 0.038f, fur);                  // body, leaning forward
            B(0f, 0.098f, 0.036f, 0.024f, 0.046f, 0.016f, pale, 6, 4);          // white chest
            B(0f, 0.165f, 0.03f, 0.028f, 0.027f, 0.032f, fur);                  // head
            B(0f, 0.158f, 0.06f, 0.014f, 0.013f, 0.02f, fur, 6, 4);             // snout
            B(0f, 0.160f, 0.079f, 0.005f, 0.004f, 0.004f, dark, 4, 3);          // nose
            for (int sd = -1; sd <= 1; sd += 2)
            {
                B(sd * 0.016f, 0.193f, 0.022f, 0.007f, 0.017f, 0.005f, fur, 4, 3);        // ear
                B(sd * 0.017f, 0.212f, 0.021f, 0.004f, 0.009f, 0.004f, dark, 4, 3);       // tuft
                B(sd * 0.019f, 0.170f, 0.048f, 0.0065f, 0.0075f, 0.005f, new Color(0.02f, 0.02f, 0.02f), 5, 4);   // eye
                B(sd * 0.021f, 0.173f, 0.051f, 0.0018f, 0.0018f, 0.0015f, new Color(0.9f, 0.9f, 0.9f), 3, 2);     // catchlight
                B(sd * 0.012f, 0.118f, 0.05f, 0.008f, 0.012f, 0.009f, fur, 4, 3);         // forepaw held up
                B(sd * 0.032f, 0.012f, 0.03f, 0.012f, 0.008f, 0.028f, dark, 5, 3);        // hind foot
            }
            // The tail: a bushy S curling up the back and over, tapering, paler at the rim.
            const int segs = 10;
            for (int i = 0; i <= segs; i++)
            {
                float f = i / (float)segs, a = f * 2.6f;
                float y = 0.02f + 0.24f * Mathf.Sin(f * 1.45f), z = -0.065f - 0.055f * Mathf.Sin(a) + 0.06f * f * f;
                float r = Mathf.Lerp(0.024f, 0.042f, Mathf.Sin(f * 2.4f)) * (1f - 0.35f * f * f);
                B(0f, y, z, r * 1.15f, r * 1.05f, r, Color.Lerp(fur * 1.05f, pale, 0.15f + 0.2f * f), 7, 5);
                B(0f, y, z, r * 0.62f, r * 0.62f, r * 0.95f, dark * 1.1f, 6, 4);
            }
            return Make("Squirrel", v, n, c, uv, t);
        }
    }
}
