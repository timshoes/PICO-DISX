using DiscGolf.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiscGolf.Course
{
    /// <summary>
    /// When the disc goes in, the basket celebrates, scaled by the score so you can tell from the tee
    /// how it went (Tim, 29 Dec): birdie or better throws a tall fountain of golden sparks above the
    /// basket and a big word in the sky with a rising chime; par gets a smaller burst; over par a
    /// small, quiet sparkle. Everything is made in code (particles, text and sound).
    /// </summary>
    public class Celebration : MonoBehaviour
    {
        [Tooltip("Height of the birdie fountain above the basket (m).")]
        public float FountainHeight = 22f;

        HoleFlow _flow;
        ParticleSystem _burst;
        TextMesh _word;
        AudioSource _audio;
        float _wordTime = -1f, _wordScale = 1f;
        Vector3 _wordBase;
        static Texture2D s_Dot;
        bool _near;

        [Tooltip("Holed from closer than this (m), the celebration plays in front of the player instead of above the basket.")]
        public float NearDistance = 6f;

        void Awake() { _flow = GetComponent<HoleFlow>(); }

        void Start()
        {
            if (_flow == null) _flow = GetComponent<HoleFlow>();
            if (_flow != null) _flow.Holed += OnHoled;
        }

        void OnDestroy() { if (_flow != null) _flow.Holed -= OnHoled; }

        void OnHoled(int strokes, int par, bool tappedIn)
        {
            if (_flow == null || _flow.Basket == null) return;
            var cam = Camera.main;
            Play(_flow.Basket.position, strokes, par, true, cam != null ? cam.transform : null);
        }

        /// <summary>Celebrate a basket at <paramref name="basket"/> for this score.</summary>
        public void Play(Vector3 basket, int strokes, int par, bool sound, Transform eye = null)
        {
            int diff = strokes - par;
            int level = diff <= -1 ? 2 : diff == 0 ? 1 : 0;   // 2 big, 1 medium, 0 small
            Vector3 at = basket + Vector3.up * 1.4f;
            // Holed from close by (a tap-in or a short putt), the player stands under the basket and a
            // fountain above it is out of sight (seen in the emulator, 29 Dec). Then the celebration
            // happens a few metres in front of them instead, lower, where they are looking.
            _near = false;
            if (eye != null)
            {
                Vector3 flat = eye.position - basket; flat.y = 0f;
                if (flat.magnitude < NearDistance)
                {
                    Vector3 fwd = eye.forward; fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.01f) fwd = -flat;
                    fwd.Normalize();
                    at = new Vector3(eye.position.x, basket.y, eye.position.z) + fwd * 4.5f + Vector3.up * 0.3f;
                    _near = true;
                }
            }
            Burst(at, level, diff);
            Word(at, level, HoleFlow.ScoreName(strokes, par) + "!");
            if (sound) Chime(at, level, diff);
            Debug.Log($"[DISX] Celebration: {HoleFlow.ScoreName(strokes, par)}, level {level}");
        }

        /// <summary>For the snapshot tool: run the celebration forward <paramref name="seconds"/> as seen from <paramref name="eye"/>.</summary>
        public void StageForPicture(Vector3 basket, int strokes, int par, Transform eye, float seconds)
        {
            if (_flow == null) _flow = GetComponent<HoleFlow>();
            Play(basket, strokes, par, false, eye);
            if (_burst != null) _burst.Simulate(seconds, true, false, true);
            if (_word != null) { _wordTime = seconds; PlaceWord(eye.position); }
        }

        /// <summary>A soft round spark, made once.</summary>
        static Texture2D Dot()
        {
            if (s_Dot != null) return s_Dot;
            const int n = 32;
            s_Dot = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Spark" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r); a = a * a * (0.6f + 0.4f * Mathf.Clamp01(1f - r * 2.5f) * 2f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
                }
            s_Dot.SetPixels32(px);
            s_Dot.Apply(true, true);
            return s_Dot;
        }

        void Burst(Vector3 at, int level, int diff)
        {
            if (_burst == null)
            {
                var glow = _flow != null ? _flow.GlowMaterial : null;
                if (glow == null) { Debug.Log("[DISX] Celebration: no glow material"); return; }
                var go = new GameObject("Celebration Sparks");
                _burst = go.AddComponent<ParticleSystem>();
                _burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _burst.main;
                main.loop = false; main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 800;
                main.gravityModifier = 0.35f;
                var em = _burst.emission; em.enabled = true; em.rateOverTime = 0f;
                var shape = _burst.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 18f; shape.radius = 0.3f;
                shape.rotation = new Vector3(-90f, 0f, 0f);   // up
                var col = _burst.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var sz = _burst.sizeOverLifetime; sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.35f));
                var mat = new Material(glow) { name = "Celebration Sparks" };
                mat.SetTexture("_MainTex", Dot());
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            _burst.transform.position = at;
            var m = _burst.main;
            Color gold = new Color(1f, 0.82f, 0.35f, 1f), white = new Color(1f, 0.98f, 0.9f, 1f), cool = new Color(0.75f, 0.9f, 1f, 1f);
            m.startColor = level == 2 ? new ParticleSystem.MinMaxGradient(gold, white)
                         : level == 1 ? new ParticleSystem.MinMaxGradient(new Color(1f, 0.88f, 0.55f, 1f), new Color(0.65f, 0.9f, 1f, 1f))
                                      : new ParticleSystem.MinMaxGradient(cool, white);
            // Speed for the top of the fountain: v = sqrt(2 g h), with the reduced gravity.
            float h = level == 2 ? FountainHeight * (diff <= -2 ? 1.4f : 1f) : level == 1 ? FountainHeight * 0.45f : 3f;
            if (_near) h = Mathf.Min(h, level == 2 ? 5f : 3.5f);   // stays in view from 4.5 m away
            float v = Mathf.Sqrt(2f * 9.81f * 0.35f * h);
            m.startSpeed = new ParticleSystem.MinMaxCurve(v * 0.7f, v);
            m.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, level == 2 ? 4.5f : 3f);
            m.startSize = level == 2 ? new ParticleSystem.MinMaxCurve(0.55f, 1.3f) : level == 1 ? new ParticleSystem.MinMaxCurve(0.4f, 0.85f) : new ParticleSystem.MinMaxCurve(0.1f, 0.22f);
            if (_near) { var ss = m.startSize; ss.constantMin *= 0.4f; ss.constantMax *= 0.4f; m.startSize = ss; }
            var shape2 = _burst.shape; shape2.angle = level == 2 ? 22f : 14f;
            _burst.Clear();
            _burst.Emit(level == 2 ? (diff <= -2 ? 520 : 380) : level == 1 ? 180 : 45);
            if (level == 2)
            {
                // A second wave a moment later, so it reads as a fountain, not a pop.
                CancelInvoke(nameof(SecondWave));
                if (Application.isPlaying) Invoke(nameof(SecondWave), 0.45f);
            }
        }

        void SecondWave() { if (_burst != null) _burst.Emit(220); }

        void Word(Vector3 at, int level, string text)
        {
            if (_word == null)
            {
                var go = new GameObject("Celebration Word");
                _word = go.AddComponent<TextMesh>();
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                _word.font = font;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                _word.fontSize = 96;
                _word.anchor = TextAnchor.MiddleCenter;
                _word.alignment = TextAlignment.Center;
            }
            _word.text = text;
            _word.color = level == 2 ? new Color(1f, 0.85f, 0.4f) : Color.white;
            _wordScale = level == 2 ? 1f : level == 1 ? 0.6f : 0.35f;
            // Above the basket's own sign, so the two never overlap.
            _wordBase = at + Vector3.up * (_near ? 3.4f : level == 2 ? 6f : 4.5f);
            _wordTime = 0f;
            _word.gameObject.SetActive(true);
        }

        void Update()
        {
            if (_word == null || _wordTime < 0f) return;
            _wordTime += Time.deltaTime;
            var cam = Camera.main;
            PlaceWord(cam != null ? cam.transform.position : _wordBase + Vector3.back);
        }

        void PlaceWord(Vector3 eye)
        {
            const float life = 4.5f;
            if (_wordTime > life) { _word.gameObject.SetActive(false); _wordTime = -1f; return; }
            float dist = Vector3.Distance(eye, _wordBase);
            // Grows in, rises slowly, fades out; sized for the distance so it reads from the tee.
            // Eases out with a slight swell past full size and back: settles, doesn't pop.
            float g = Mathf.Clamp01(_wordTime / 0.6f);
            float grow = 1f - (1f - g) * (1f - g) * (1f - g) + Mathf.Sin(g * Mathf.PI) * 0.06f;
            float fade = 1f - Mathf.SmoothStep(0f, 1f, (_wordTime - (life - 1f)) / 1f);
            _word.transform.position = _wordBase + Vector3.up * (_wordTime * 0.4f);
            _word.transform.rotation = Quaternion.LookRotation(_word.transform.position - eye, Vector3.up);
            _word.characterSize = Mathf.Clamp(dist * 0.02f, 0.05f, 2f) * _wordScale * grow;
            var c = _word.color; c.a = fade; _word.color = c;
        }

        void Chime(Vector3 at, int level, int diff)
        {
            if (_audio == null)
            {
                var go = new GameObject("Celebration Sound");
                _audio = go.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.spatialBlend = 0.6f;   // from the basket, but heard from the tee
                _audio.minDistance = 20f; _audio.maxDistance = 400f;
            }
            _audio.transform.position = at;
            _audio.clip = AudioSynth.Celebration(level, diff <= -2);
            _audio.volume = level == 2 ? 0.9f : level == 1 ? 0.6f : 0.35f;
            _audio.Play();
            // The nature sounds step back while the chime plays, and the hand feels it: one soft
            // pulse, or a rising three for a birdie or better.
            WorldAudio.Duck(level == 2 ? 3.5f : 2.5f);
            WorldAudio.Rumble(0.05f, 0.25f, 0.05f);
            if (level == 2) { WorldAudio.Rumble(0.2f, 0.32f, 0.05f); WorldAudio.Rumble(0.35f, 0.4f, 0.07f); }
        }
    }
}
