using System.Collections.Generic;
using DiscGolf.Course;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.World
{
    /// <summary>
    /// The sound of the place, positioned in the world: each waterfall roars from its foot, the river
    /// and the creeks murmur along their banks, wind moves through the groves, birds call from trees
    /// near the player. The disc whooshes away from you (with Doppler) and the chains ring from the
    /// basket. All sounds are made in code. Once the world is built the sources are placed under it,
    /// so they move with the course.
    /// Also the feel of play: a small puff of dust, grass, needles or spray where the disc hits, an
    /// impact sound for what it hit, controller vibration (release, chains, landing), a little echo
    /// in the slot canyon and the grove, sounds muffled behind rock, and the nature sounds dipping
    /// while a basket is celebrated. No camera shake or hit stop: in VR those make people sick.
    /// </summary>
    public class WorldAudio : MonoBehaviour
    {
        public WorldGenerator World;
        [Range(0f, 1f)] public float AmbientVolume = 0.9f;

        public static WorldAudio Instance { get; private set; }

        AudioClip _waterfall, _river, _wind, _whoosh, _chains;
        readonly AudioClip[] _impact = new AudioClip[6];
        readonly List<AudioClip> _birdCalls = new List<AudioClip>();
        readonly List<AudioSource> _birdSources = new List<AudioSource>();
        readonly List<float> _birdNext = new List<float>();
        readonly Dictionary<DiscFlight, AudioSource> _whooshes = new Dictionary<DiscFlight, AudioSource>();
        readonly HashSet<DiscFlight> _splashed = new HashSet<DiscFlight>();
        readonly HashSet<DiscFlight> _touched = new HashSet<DiscFlight>();
        ThrowInput _hub;
        bool _placed;

        /// <summary>A sound that is ducked, muffled behind rock, or dulled with distance.</summary>
        class Amb
        {
            public AudioSource Src;
            public float BaseVolume;
            public bool Duck;
            public AudioLowPassFilter Filter;   // null: no occlusion or air absorption
            public float Margin;                // a hit closer than this to the source is the source itself
            public float Lift;                  // aim the ray this far above the source, clear of the ground it sits on
            public float Occ, OccTarget;
        }
        readonly List<Amb> _amb = new List<Amb>();
        int _occNext;
        float _duck = 1f, _duckUntil = -1f;

        void Awake() { Instance = this; }

        void Start()
        {
            _waterfall = AudioSynth.Waterfall(11);
            _river = AudioSynth.River(12);
            _wind = AudioSynth.Wind(13);
            _whoosh = AudioSynth.Whoosh(14);
            _chains = AudioSynth.Chains(15);
            for (int i = 0; i < _impact.Length; i++) _impact[i] = AudioSynth.Impact((AudioSynth.Surface)i, 40 + i);
            for (int i = 0; i < 6; i++) _birdCalls.Add(AudioSynth.Bird(100 + i));
            foreach (var b in FindObjectsByType<BasketCatch>(FindObjectsSortMode.None))
            {
                var catcher = b;
                var src = Source(b.gameObject, _chains, false, 3f, 60f, 1f);
                var amb = Track(src, 1f, false, 1.5f, true);
                amb.Lift = 1f;   // the chains, not the ground at the foot of the pole
                // Every hit rings, catches and blow-throughs alike; harder hits ring louder.
                catcher.Rattled += (_, speed) =>
                {
                    src.pitch = Random.Range(0.94f, 1.06f);
                    amb.BaseVolume = Mathf.Clamp(0.45f + speed * 0.05f, 0.45f, 1f);
                    src.volume = amb.BaseVolume * (1f - 0.3f * amb.Occ);
                    src.Play();
                    // In the hand: a thunk, then the chains rattling down.
                    float k = Mathf.Clamp01(speed / 10f);
                    Rumble(0f, 0.35f + 0.3f * k, 0.05f);
                    Rumble(0.09f, 0.18f, 0.03f);
                    Rumble(0.17f, 0.14f, 0.03f);
                    Rumble(0.27f, 0.1f, 0.03f);
                };
            }
            _hub = ThrowInput.Instance;
            if (_hub != null) _hub.Thrown += OnThrown;
            DiscFlight.Impact += OnImpact;
        }

        void OnDestroy()
        {
            if (_hub != null) _hub.Thrown -= OnThrown;
            DiscFlight.Impact -= OnImpact;
            if (Instance == this) Instance = null;
        }

        static AudioSource Source(GameObject host, AudioClip clip, bool loop, float minDist, float maxDist, float volume)
        {
            var s = host.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minDist;
            s.maxDistance = maxDist;
            // Still sources get no Doppler: when the course slides to the next lie every one of them
            // would warble in pitch. Only the flying disc moves for real.
            s.dopplerLevel = 0f;
            s.spread = 40f;
            s.volume = volume;
            return s;
        }

        Amb Track(AudioSource s, float baseVolume, bool duck, float margin, bool filter)
        {
            var a = new Amb { Src = s, BaseVolume = baseVolume, Duck = duck, Margin = margin };
            if (filter)
            {
                a.Filter = s.gameObject.AddComponent<AudioLowPassFilter>();
                a.Filter.cutoffFrequency = 22000f;
                a.Filter.lowpassResonanceQ = 1f;
            }
            _amb.Add(a);
            return a;
        }

        AudioSource Emitter(string name, Vector3 localPos, AudioClip clip, bool loop, float minDist, float maxDist, float volume, bool filter = false, float margin = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(World.Root, false);
            go.transform.localPosition = localPos;
            var s = Source(go, clip, loop, minDist, maxDist, volume * AmbientVolume);
            Track(s, volume * AmbientVolume, true, margin, filter);
            if (loop) { s.time = Random.Range(0f, clip.length); s.playOnAwake = true; s.Play(); }
            return s;
        }

        void PlaceAmbience()
        {
            _placed = true;
            var r = World.Recipe;
            r.ClampFeel();
            foreach (var w in World.WaterfallSpots) Emitter("Waterfall Sound", w + Vector3.up * 8f, _waterfall, true, 45f, 1100f, 1f, true, 14f);
            if (Mathf.Abs(r.RiverOffset) > 1f)
                for (float z = -120f; z < r.ValleyLength; z += 45f)
                    Emitter("River Sound", new Vector3(World.RiverX(z), 0.3f, z), _river, true, 5f, 90f, 0.55f);
            int creeks = PlaceHoleWater();
            var trees = World.TreeSpots;
            if (trees.Count > 0)
                for (int i = 0; i < 4; i++)
                    Emitter("Wind Sound", trees[(i * 7919) % trees.Count], _wind, true, 20f, 260f, 0.45f, true, 6f);
            // Close wind all around, so the air moves even out in the meadow.
            var near = Source(gameObject, _wind, true, 1f, 50f, 0.18f * AmbientVolume);
            near.spatialBlend = 0f; near.time = 3f; near.reverbZoneMix = 0f; near.Play();
            Track(near, 0.18f * AmbientVolume, true, 0f, false);
            for (int i = 0; i < r.Birds && trees.Count > 0; i++)
            {
                var s = Emitter("Bird", trees[(i * 104729 + 31) % trees.Count], _birdCalls[i % _birdCalls.Count], false, 4f, 110f, 0.7f);
                _birdSources.Add(s);
                _birdNext.Add(Time.time + Random.Range(1f, 8f));
            }
            int zones = PlaceReverb(r.Reverb);
            BuildEffects();
            Debug.Log($"[DISX] Audio: {World.WaterfallSpots.Count} falls, river, {creeks} creek/pool, wind, {_birdSources.Count} birds, {zones} echo zones, {_amb.Count} tracked sources");
        }

        /// <summary>A murmur at each hole's own water (the creek, the turquoise river): found by looking for water near the lane.</summary>
        int PlaceHoleWater()
        {
            if (World.Course == null) return 0;
            int placed = 0;
            foreach (var h in World.Course.Holes)
            {
                if (h.Area != Area.Stream && h.Area != Area.Pool) continue;
                Vector2 dir = h.Direction, side = new Vector2(dir.y, -dir.x), mid = (h.Tee + h.Basket) * 0.5f;
                float len = Vector2.Distance(h.Tee, h.Basket), best = float.MaxValue;
                Vector2 spot = default;
                for (float t = -0.2f; t <= 1.2f; t += 0.1f)
                    for (float u = -45f; u <= 45f; u += 4f)
                    {
                        Vector2 p = h.Tee + dir * (len * t) + side * u;
                        if (!World.InWater(p.x, p.y)) continue;
                        float d = (p - mid).sqrMagnitude;
                        if (d < best) { best = d; spot = p; }
                    }
                if (best == float.MaxValue) continue;
                Emitter("Creek Sound", new Vector3(spot.x, World.HeightAt(spot.x, spot.y) + 0.6f, spot.y), _river, true, 4f, 70f, 0.5f, true, 2f);
                _amb[_amb.Count - 1].Lift = 1.5f;   // above the banks of its channel
                placed++;
            }
            return placed;
        }

        /// <summary>
        /// A little echo between the slot canyon's walls and under the giant trees (built-in reverb
        /// zones: one reverb for the whole mix, so the cost does not grow with the number of sounds).
        /// </summary>
        int PlaceReverb(float amount)
        {
            if (amount <= 0.01f || World.Course == null) return 0;
            int n = 0;
            int gain = Mathf.RoundToInt(2000f * Mathf.Log10(Mathf.Max(amount, 0.01f)));   // millibels
            foreach (var h in World.Course.Holes)
            {
                bool canyon = h.Area == Area.SlotCanyon, grove = h.Area == Area.Sequoia;
                if (!canyon && !grove) continue;
                Vector2 mid = (h.Tee + h.Basket) * 0.5f;
                float half = Vector2.Distance(h.Tee, h.Basket) * 0.5f;
                var go = new GameObject(canyon ? "Canyon Echo" : "Grove Echo");
                go.transform.SetParent(World.Root, false);
                go.transform.localPosition = new Vector3(mid.x, World.HeightAt(mid.x, mid.y) + 2f, mid.y);
                var z = go.AddComponent<AudioReverbZone>();
                z.reverbPreset = AudioReverbPreset.User;
                z.minDistance = half + (canyon ? 4f : 10f);
                z.maxDistance = z.minDistance + 25f;
                if (canyon)
                {
                    // Stone close on both sides: quick bright reflections, a two-second tail.
                    z.room = -900 + gain; z.roomHF = -250; z.roomLF = 0;
                    z.decayTime = 2.2f; z.decayHFRatio = 0.6f;
                    z.reflections = -500 + gain; z.reflectionsDelay = 0.012f;
                    z.reverb = -350 + gain; z.reverbDelay = 0.028f;
                    z.diffusion = 80f; z.density = 100f;
                }
                else
                {
                    // Soft bark and needles: a short, dark tail.
                    z.room = -1700 + gain; z.roomHF = -1100; z.roomLF = 0;
                    z.decayTime = 1.2f; z.decayHFRatio = 0.45f;
                    z.reflections = -2000 + gain; z.reflectionsDelay = 0.02f;
                    z.reverb = -1300 + gain; z.reverbDelay = 0.04f;
                    z.diffusion = 100f; z.density = 100f;
                }
                z.HFReference = 5000f; z.LFReference = 250f;
                n++;
            }
            return n;
        }

        void OnThrown(ThrowRelease release, DiscFlight disc)
        {
            if (disc == null) return;
            _splashed.Remove(disc);
            _touched.Remove(disc);
            if (!_whooshes.TryGetValue(disc, out var s) || s == null)
            {
                s = Source(disc.gameObject, _whoosh, true, 0.6f, 40f, 0f);
                s.dopplerLevel = 1.2f;   // the disc passing you rises then falls in pitch
                _whooshes[disc] = s;
            }
            s.time = Random.Range(0f, _whoosh.length);
            s.Play();
            // A firm, short pulse as the disc leaves the hand; harder throws a little firmer.
            if (release.Source != ThrowInputMode.Hands)
                Rumble(0f, 0.3f + 0.35f * Mathf.Clamp01(release.Speed / 25f), 0.06f);
        }

        // ---------------------------------------------------------------- vibration

        struct Buzz { public float At, Amp, Dur; }
        readonly Buzz[] _buzz = new Buzz[16];
        int _buzzCount;

        /// <summary>Queue a pulse on the throwing hand's controller, <paramref name="delay"/> seconds from now.</summary>
        public static void Rumble(float delay, float amplitude, float seconds)
        {
            var w = Instance;
            if (w == null) { DisxHaptics.Pulse(ThrowInput.Instance == null || ThrowInput.Instance.RightHanded, amplitude, seconds); return; }
            if (w._buzzCount >= w._buzz.Length) return;
            w._buzz[w._buzzCount++] = new Buzz { At = Time.time + delay, Amp = amplitude, Dur = seconds };
        }

        void TickRumble()
        {
            if (_buzzCount == 0) return;
            bool right = _hub == null || _hub.RightHanded;
            for (int i = _buzzCount - 1; i >= 0; i--)
            {
                if (Time.time < _buzz[i].At) continue;
                DisxHaptics.Pulse(right, _buzz[i].Amp, _buzz[i].Dur);
                _buzz[i] = _buzz[--_buzzCount];
            }
        }

        /// <summary>Dip the nature sounds for a while (the celebration plays over them).</summary>
        public static void Duck(float seconds)
        {
            if (Instance != null) Instance._duckUntil = Mathf.Max(Instance._duckUntil, Time.time + seconds);
        }

        // ---------------------------------------------------------------- impacts

        ParticleSystem _puffs, _bits, _rings;
        readonly AudioSource[] _hitSources = new AudioSource[3];
        int _hitNext;

        void BuildEffects()
        {
            for (int i = 0; i < _hitSources.Length; i++)
            {
                var go = new GameObject("Impact Sound " + i);
                go.transform.SetParent(transform, false);
                _hitSources[i] = Source(go, null, false, 2f, 80f, 1f);
            }
            var template = HoleFlow.Current != null ? HoleFlow.Current.GlowMaterial : null;
            Shader glow = template != null ? template.shader : Shader.Find("DiscGolf/Glow");
            if (glow == null) { Debug.Log("[DISX] Impacts: no glow shader, sounds only"); return; }
            var soft = SoftDot(); var ring = RingTex();
            // Puffs: soft dust and mist, barely falling, slowed by the air. Also needles drifting down.
            _puffs = MakeSystem("Impact Puffs", glow, soft, 0.12f, 1.6f, 96, ParticleSystemRenderMode.Billboard,
                AnimationCurve.EaseInOut(0f, 0.55f, 1f, 1.6f));
            // Bits: grass flecks, grit and droplets, thrown up and falling back.
            _bits = MakeSystem("Impact Bits", glow, soft, 1f, 0f, 96, ParticleSystemRenderMode.Billboard,
                AnimationCurve.Linear(0f, 1f, 1f, 0.6f));
            // Rings spreading on water.
            _rings = MakeSystem("Impact Rings", glow, ring, 0f, 0f, 8, ParticleSystemRenderMode.HorizontalBillboard,
                new AnimationCurve(new Keyframe(0f, 0.15f, 0f, 2.2f), new Keyframe(1f, 1f, 0.3f, 0f)));
        }

        ParticleSystem MakeSystem(string name, Shader shader, Texture2D tex, float gravity, float drag, int max,
            ParticleSystemRenderMode mode, AnimationCurve size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, size);
            if (drag > 0f) { var lv = ps.limitVelocityOverLifetime; lv.enabled = true; lv.limit = 100f; lv.drag = drag; }
            var mat = new Material(shader) { name = name };
            mat.SetTexture("_MainTex", tex);
            mat.SetFloat("_NearFade", 1.2f);   // fade as it nears the eyes: no flat cards in your face
            mat.SetColor("_Color", Color.white);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = mode;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.None;
            ps.Play();   // emission is off, so nothing appears until an impact emits
            return ps;
        }

        static Texture2D s_Soft, s_Ring;

        /// <summary>A soft round blob: a gaussian, so the edge of a puff never shows.</summary>
        static Texture2D SoftDot()
        {
            if (s_Soft != null) return s_Soft;
            const int n = 32;
            s_Soft = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Soft Puff" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Exp(-(dx * dx + dy * dy) * 4.5f) * Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 6f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            s_Soft.SetPixels32(px); s_Soft.Apply(true, true);
            return s_Soft;
        }

        /// <summary>A thin soft ring, for ripples.</summary>
        static Texture2D RingTex()
        {
            if (s_Ring != null) return s_Ring;
            const int n = 64;
            s_Ring = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Ripple" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = (Mathf.Sqrt(dx * dx + dy * dy) - 0.8f) / 0.09f;
                    float a = Mathf.Exp(-d * d) * 0.9f;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            s_Ring.SetPixels32(px); s_Ring.Apply(true, true);
            return s_Ring;
        }

        void OnImpact(DiscFlight disc, Vector3 point, Vector3 normal, float speed, Collider hit)
        {
            if (!_placed || World == null || World.Root == null) return;
            Vector3 local = World.Root.InverseTransformPoint(point);
            // Under water the splash has already happened at the surface; the bed makes no sound.
            if (World.InWater(local.x, local.z)) return;
            var surface = Classify(hit, local, out bool leaves);
            float k = Mathf.Clamp01(speed / 14f);

            PlayHit(surface, point, 0.2f + 0.7f * k);
            Effects(surface, point, normal, k, leaves);

            // The first touch of a throw: a faint tick in the hand, fainter the farther away it lands.
            if (_touched.Add(disc) && surface != AudioSynth.Surface.Metal)
            {
                float dist = Camera.main != null ? Vector3.Distance(Camera.main.transform.position, point) : 30f;
                Rumble(0f, (0.1f + 0.15f * k) * Mathf.Lerp(1f, 0.4f, Mathf.Clamp01(dist / 60f)), 0.04f);
            }
            else if (surface == AudioSynth.Surface.Metal) Rumble(0f, 0.25f + 0.2f * k, 0.04f);
        }

        AudioSynth.Surface Classify(Collider hit, Vector3 local, out bool leaves)
        {
            leaves = false;
            if (hit == null) return AudioSynth.Surface.Grass;
            if (hit.GetComponentInParent<BasketCatch>() != null) return AudioSynth.Surface.Metal;
            string nm = hit.name;
            if (nm == "Trunk" || nm.Contains("Sequoia") || nm.Contains("Redwood") || nm.Contains("Tree") || nm.Contains("Pine"))
            { leaves = true; return AudioSynth.Surface.Wood; }
            if (nm.StartsWith("Saguaro")) return AudioSynth.Surface.Wood;
            if (nm.StartsWith("Ground")) return Desert(local) ? AudioSynth.Surface.Dust : AudioSynth.Surface.Grass;
            return AudioSynth.Surface.Rock;
        }

        bool Desert(Vector3 local)
        {
            if (World.Course == null) return false;
            var h = World.Course.Nearest(local.x, local.z, out _, out _);
            return h != null && (h.Area == Area.RedRock || h.Area == Area.SlotCanyon || h.Area == Area.DesertRiver);
        }

        void PlayHit(AudioSynth.Surface surface, Vector3 at, float volume)
        {
            var s = _hitSources[_hitNext];
            _hitNext = (_hitNext + 1) % _hitSources.Length;
            if (s == null) return;
            s.transform.position = at;
            s.clip = _impact[(int)surface];
            s.pitch = Random.Range(0.9f, 1.1f);
            s.volume = volume;
            s.Play();
        }

        void Effects(AudioSynth.Surface surface, Vector3 at, Vector3 normal, float k, bool leaves)
        {
            float amount = DisxLook.FeelImpacts;
            if (amount <= 0.01f || _puffs == null) return;
            Vector3 up = normal.y > 0.2f ? normal : Vector3.up;
            switch (surface)
            {
                case AudioSynth.Surface.Grass:
                    Emit(_bits, at, up, Count(7, k, amount), 1.2f, 2.8f, 0.035f, 0.06f, 0.5f, 0.9f,
                         new Color(0.42f, 0.56f, 0.24f, 0.95f), new Color(0.62f, 0.66f, 0.34f, 0.95f), 0.5f);
                    Emit(_puffs, at + up * 0.1f, up, Count(3, k, amount), 0.3f, 0.7f, 0.25f, 0.45f, 0.9f, 1.4f,
                         new Color(0.80f, 0.78f, 0.62f, 0.35f), new Color(0.86f, 0.84f, 0.72f, 0.3f), 0.8f);
                    break;
                case AudioSynth.Surface.Dust:
                    Emit(_puffs, at + up * 0.1f, up, Count(6, k, amount), 0.4f, 1.1f, 0.35f, 0.7f, 1.2f, 2f,
                         new Color(0.80f, 0.55f, 0.38f, 0.45f), new Color(0.88f, 0.70f, 0.52f, 0.4f), 0.9f);
                    Emit(_bits, at, up, Count(4, k, amount), 1f, 2.2f, 0.02f, 0.035f, 0.4f, 0.7f,
                         new Color(0.62f, 0.38f, 0.24f, 0.9f), new Color(0.74f, 0.50f, 0.34f, 0.9f), 0.6f);
                    break;
                case AudioSynth.Surface.Rock:
                    Emit(_puffs, at + normal * 0.05f, normal, Count(3, k, amount), 0.3f, 0.8f, 0.18f, 0.35f, 0.7f, 1.1f,
                         new Color(0.78f, 0.74f, 0.68f, 0.35f), new Color(0.84f, 0.70f, 0.58f, 0.3f), 0.9f);
                    Emit(_bits, at, normal, Count(4, k, amount), 1.5f, 3f, 0.015f, 0.03f, 0.3f, 0.6f,
                         new Color(0.55f, 0.52f, 0.48f, 0.9f), new Color(0.70f, 0.60f, 0.50f, 0.9f), 0.8f);
                    break;
                case AudioSynth.Surface.Wood:
                    if (!leaves) break;
                    // Needles and bits of leaf shaken loose above the hit, drifting down.
                    int n = Count(9, k, amount);
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 off = Random.insideUnitCircle * 1.6f;
                        var p = new ParticleSystem.EmitParams
                        {
                            position = at + new Vector3(off.x, Random.Range(1.2f, 4f), off.y),
                            velocity = new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(-1.2f, -0.4f), Random.Range(-0.3f, 0.3f)),
                            startSize = Random.Range(0.035f, 0.07f),
                            startLifetime = Random.Range(2.2f, 3.4f),
                            startColor = Color.Lerp(new Color(0.20f, 0.32f, 0.12f, 0.95f), new Color(0.48f, 0.42f, 0.20f, 0.95f), Random.value),
                        };
                        _puffs.Emit(p, 1);
                    }
                    break;
            }
        }

        static int Count(int full, float k, float amount) => Mathf.Max(1, Mathf.RoundToInt(full * (0.5f + 0.5f * k) * amount));

        static void Emit(ParticleSystem ps, Vector3 at, Vector3 up, int count, float vMin, float vMax,
            float sMin, float sMax, float lMin, float lMax, Color a, Color b, float spread)
        {
            if (ps == null) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (up + Random.insideUnitSphere * spread).normalized;
                var p = new ParticleSystem.EmitParams
                {
                    position = at + Random.insideUnitSphere * 0.08f,
                    velocity = dir * Random.Range(vMin, vMax),
                    startSize = Random.Range(sMin, sMax),
                    startLifetime = Random.Range(lMin, lMax),
                    startColor = Color.Lerp(a, b, Random.value),
                };
                ps.Emit(p, 1);
            }
        }

        /// <summary>The disc goes into water: a plop, droplets thrown up, a breath of spray and two rings.</summary>
        void Splash(Vector3 at, float speed)
        {
            float k = Mathf.Clamp01(speed / 18f);
            PlayHit(AudioSynth.Surface.Water, at, 0.35f + 0.6f * k);
            Rumble(0f, 0.12f, 0.04f);
            float amount = DisxLook.FeelImpacts;
            if (amount <= 0.01f || _bits == null) return;
            Emit(_bits, at, Vector3.up, Count(16, k, amount), 1.5f, 3.6f, 0.02f, 0.045f, 0.5f, 0.9f,
                 new Color(0.85f, 0.93f, 1f, 0.8f), new Color(1f, 1f, 1f, 0.9f), 0.45f);
            Emit(_puffs, at + Vector3.up * 0.15f, Vector3.up, Count(3, k, amount), 0.3f, 0.8f, 0.3f, 0.5f, 0.8f, 1.3f,
                 new Color(0.92f, 0.96f, 1f, 0.3f), new Color(1f, 1f, 1f, 0.25f), 0.6f);
            if (_rings == null) return;
            Vector3 flat = at + Vector3.up * 0.02f;
            _rings.Emit(new ParticleSystem.EmitParams { position = flat, startSize = 1.6f + k, startLifetime = 1.5f, startColor = new Color(1f, 1f, 1f, 0.55f) }, 1);
            _rings.Emit(new ParticleSystem.EmitParams { position = flat, startSize = 2.8f + 1.5f * k, startLifetime = 2.3f, startColor = new Color(1f, 1f, 1f, 0.35f) }, 1);
        }

        // ---------------------------------------------------------------- every frame

        void Update()
        {
            if (!_placed && World != null && World.IsReady && World.Root != null) PlaceAmbience();
            if (_hub == null) _hub = ThrowInput.Instance;
            // Bare hands: leave the controllers (perhaps on the table) still.
            DisxHaptics.ControllersInUse = _hub == null || _hub.ActiveSource == null || _hub.ActiveSource.Mode != ThrowInputMode.Hands;
            TickRumble();

            Vector3 eye = Camera.main != null ? Camera.main.transform.position : transform.position;
            for (int i = 0; i < _birdSources.Count; i++)
            {
                if (Time.time < _birdNext[i] || _birdSources[i] == null) continue;
                var s = _birdSources[i];
                MoveNearPlayer(s.transform, eye);
                s.clip = _birdCalls[Random.Range(0, _birdCalls.Count)];
                s.pitch = Random.Range(0.9f, 1.12f);
                if (s.isActiveAndEnabled) s.Play();
                // Sometimes a bird answers itself, then rests.
                _birdNext[i] = Time.time + (Random.value < 0.3f ? Random.Range(0.6f, 1.4f) : Random.Range(5f, 16f));
            }

            foreach (var kv in _whooshes)
            {
                var disc = kv.Key; var s = kv.Value;
                if (disc == null || s == null) continue;
                if (!disc.IsLoose) { if (s.isPlaying) s.volume = Mathf.MoveTowards(s.volume, 0f, Time.deltaTime * 3f); if (s.volume <= 0f) s.Stop(); continue; }
                var rb = disc.GetComponent<Rigidbody>();
                Vector3 vel = rb != null ? rb.linearVelocity : Vector3.zero;
                float v = vel.magnitude;
                s.volume = Mathf.Clamp01(v / 22f) * 0.9f;
                s.pitch = 0.7f + Mathf.Clamp01(v / 25f) * 0.7f;
                if (_placed && !_splashed.Contains(disc) && vel.y < 0f) CheckSplash(disc, v);
            }

            Mix(eye);
        }

        /// <summary>Water has no collider, so the splash is found here: the disc drops into a pool or stream.</summary>
        void CheckSplash(DiscFlight disc, float speed)
        {
            Vector3 local = World.Root.InverseTransformPoint(disc.transform.position);
            if (!World.InWater(local.x, local.z)) return;
            if (local.y > World.HeightAt(local.x, local.z) + 1.0f) return;   // surfaces sit about a metre above the bed
            _splashed.Add(disc);
            Splash(disc.transform.position, speed);
        }

        /// <summary>A bird calls from a tree near the player, so the birdsong is always around you.</summary>
        void MoveNearPlayer(Transform bird, Vector3 eye)
        {
            var trees = World != null ? World.TreeSpots : null;
            if (trees == null || trees.Count == 0 || World.Root == null) return;
            Vector3 me = World.Root.InverseTransformPoint(eye);
            for (int tries = 0; tries < 8; tries++)
            {
                Vector3 t = trees[Random.Range(0, trees.Count)];
                float dx = t.x - me.x, dz = t.z - me.z, d2 = dx * dx + dz * dz;
                if (d2 > 12f * 12f && d2 < 75f * 75f) { bird.localPosition = t; return; }
            }
        }

        /// <summary>
        /// Volumes and filters: the duck during a celebration, sounds muffled when rock stands between
        /// them and you (one ray a frame, taking turns), and far sounds losing their highs in the air.
        /// </summary>
        void Mix(Vector3 eye)
        {
            if (_amb.Count == 0) return;
            float depth = World != null ? Mathf.Clamp(World.Recipe.CelebrationDuck, 0f, 0.8f) : 0.45f;
            float duckTarget = Time.time < _duckUntil ? 1f - depth : 1f;
            // Down in a quarter second, back up over a second and a half.
            _duck = Mathf.MoveTowards(_duck, duckTarget, Time.deltaTime * (duckTarget < _duck ? 3f : 0.6f));
            float occlusion = World != null ? Mathf.Clamp01(World.Recipe.Occlusion) : 1f;

            // One occlusion ray this frame.
            if (occlusion > 0.01f)
            {
                for (int tries = 0; tries < _amb.Count; tries++)
                {
                    _occNext = (_occNext + 1) % _amb.Count;
                    var a = _amb[_occNext];
                    if (a.Filter == null || a.Src == null || !a.Src.isPlaying) continue;
                    Vector3 to = a.Src.transform.position + Vector3.up * a.Lift, d = to - eye;
                    float len = d.magnitude;
                    if (len < 2f || len > a.Src.maxDistance) { a.OccTarget = 0f; break; }
                    Vector3 dir = d / len, from = eye + dir * 0.6f;
                    a.OccTarget = Physics.Raycast(from, dir, out var hit, len - 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                                  && hit.distance < len - 0.6f - a.Margin ? occlusion : 0f;
                    break;
                }
            }

            for (int i = 0; i < _amb.Count; i++)
            {
                var a = _amb[i];
                if (a.Src == null) continue;
                a.Occ = Mathf.MoveTowards(a.Occ, a.OccTarget, Time.deltaTime * 2.5f);
                float vol = a.BaseVolume * (a.Duck ? _duck : 1f) * (1f - 0.3f * a.Occ);
                if (Mathf.Abs(a.Src.volume - vol) > 0.002f) a.Src.volume = vol;
                if (a.Filter == null) continue;
                // Air takes the highs off far sounds; rock takes off much more.
                float dist = Vector3.Distance(eye, a.Src.transform.position);
                float cutoff = 22000f / (1f + dist / 150f) * Mathf.Lerp(1f, 0.08f, a.Occ);
                if (Mathf.Abs(a.Filter.cutoffFrequency - cutoff) > cutoff * 0.03f) a.Filter.cutoffFrequency = cutoff;
            }
        }
    }
}
