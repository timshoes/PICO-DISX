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

        void Start()
        {
            _flow = GetComponent<HoleFlow>();
            if (_flow != null) _flow.Holed += OnHoled;
        }

        void OnDestroy() { if (_flow != null) _flow.Holed -= OnHoled; }

        void OnHoled(int strokes, int par, bool tappedIn)
        {
            if (_flow == null || _flow.Basket == null) return;
            int diff = strokes - par;
            int level = diff <= -1 ? 2 : diff == 0 ? 1 : 0;   // 2 big, 1 medium, 0 small
            Vector3 at = _flow.Basket.position + Vector3.up * 1.4f;
            Burst(at, level, diff);
            Word(at, level, HoleFlow.ScoreName(strokes, par) + "!");
            Chime(at, level, diff);
        }

        void Burst(Vector3 at, int level, int diff)
        {
            if (_burst == null)
            {
                var gen = FindAnyObjectByType<WorldGenerator>();
                if (gen == null || gen.MistMaterial == null) return;
                var go = new GameObject("Celebration Sparks");
                _burst = go.AddComponent<ParticleSystem>();
                _burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _burst.main;
                main.loop = false; main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 600;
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
                sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
                var mat = new Material(gen.MistMaterial) { name = "Celebration Sparks" };
                if (mat.HasProperty("_Near")) mat.SetFloat("_Near", 0.2f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            _burst.transform.position = at;
            var m = _burst.main;
            Color gold = new Color(1f, 0.82f, 0.35f, 1f), white = new Color(1f, 0.98f, 0.9f, 1f), cool = new Color(0.75f, 0.9f, 1f, 1f);
            m.startColor = level == 2 ? new ParticleSystem.MinMaxGradient(gold, white)
                         : level == 1 ? new ParticleSystem.MinMaxGradient(white, cool)
                                      : new ParticleSystem.MinMaxGradient(cool, white);
            // Speed for the top of the fountain: v = sqrt(2 g h), with the reduced gravity.
            float h = level == 2 ? FountainHeight * (diff <= -2 ? 1.4f : 1f) : level == 1 ? FountainHeight * 0.45f : 3f;
            float v = Mathf.Sqrt(2f * 9.81f * 0.35f * h);
            m.startSpeed = new ParticleSystem.MinMaxCurve(v * 0.7f, v);
            m.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, level == 2 ? 4.5f : 3f);
            m.startSize = level == 2 ? new ParticleSystem.MinMaxCurve(0.35f, 0.8f) : level == 1 ? new ParticleSystem.MinMaxCurve(0.22f, 0.5f) : new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            var shape2 = _burst.shape; shape2.angle = level == 2 ? 22f : 14f;
            _burst.Clear();
            _burst.Emit(level == 2 ? (diff <= -2 ? 520 : 380) : level == 1 ? 160 : 45);
            if (level == 2)
            {
                // A second wave a moment later, so it reads as a fountain, not a pop.
                CancelInvoke(nameof(SecondWave));
                Invoke(nameof(SecondWave), 0.45f);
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
            _wordScale = level == 2 ? 1f : level == 1 ? 0.55f : 0.3f;
            _wordBase = at + Vector3.up * (level == 2 ? 3.5f : 2f);
            _wordTime = 0f;
            _word.gameObject.SetActive(true);
        }

        void Update()
        {
            if (_word == null || _wordTime < 0f) return;
            _wordTime += Time.deltaTime;
            const float life = 4.5f;
            if (_wordTime > life) { _word.gameObject.SetActive(false); _wordTime = -1f; return; }
            var cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : _wordBase + Vector3.back;
            float dist = Vector3.Distance(eye, _wordBase);
            // Grows in, rises slowly, fades out; sized for the distance so it reads from the tee.
            float grow = Mathf.SmoothStep(0f, 1f, _wordTime / 0.5f);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, (_wordTime - (life - 1f)) / 1f);
            _word.transform.position = _wordBase + Vector3.up * (_wordTime * 0.4f);
            _word.transform.rotation = Quaternion.LookRotation(_word.transform.position - eye, Vector3.up);
            _word.characterSize = Mathf.Clamp(dist * 0.012f, 0.03f, 1.2f) * _wordScale * grow;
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
        }
    }
}
