using System.Collections;
using System.Collections.Generic;
using DiscGolf.Course;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>
    /// The sound of the place, positioned in the world: each waterfall roars from its foot, the river
    /// murmurs along its bank, wind moves through the groves, birds call from real trees. The disc
    /// whooshes away from you and the chains ring from the basket. All sounds are made in code.
    /// Once the world is built the sources are placed under it, so they move with the course.
    /// </summary>
    public class WorldAudio : MonoBehaviour
    {
        public WorldGenerator World;
        [Range(0f, 1f)] public float AmbientVolume = 0.9f;
        public int Birds = 7;

        AudioClip _waterfall, _river, _wind, _whoosh, _chains;
        readonly List<AudioClip> _birdCalls = new List<AudioClip>();
        readonly List<AudioSource> _birdSources = new List<AudioSource>();
        readonly List<float> _birdNext = new List<float>();
        readonly Dictionary<DiscFlight, AudioSource> _whooshes = new Dictionary<DiscFlight, AudioSource>();
        ThrowInput _hub;
        bool _placed;

        void Start()
        {
            _waterfall = AudioSynth.Waterfall(11);
            _river = AudioSynth.River(12);
            _wind = AudioSynth.Wind(13);
            _whoosh = AudioSynth.Whoosh(14);
            _chains = AudioSynth.Chains(15);
            for (int i = 0; i < 6; i++) _birdCalls.Add(AudioSynth.Bird(100 + i));
            foreach (var b in FindObjectsByType<BasketCatch>(FindObjectsSortMode.None))
            {
                var catcher = b;
                var src = Source(b.gameObject, _chains, false, 3f, 60f, 1f);
                // Every hit rings, catches and blow-throughs alike; harder hits ring louder.
                catcher.Rattled += (_, speed) => { src.pitch = Random.Range(0.94f, 1.06f); src.volume = Mathf.Clamp(0.45f + speed * 0.05f, 0.45f, 1f); src.Play(); };
            }
            _hub = ThrowInput.Instance;
            if (_hub != null) _hub.Thrown += OnThrown;
        }

        void OnDestroy() { if (_hub != null) _hub.Thrown -= OnThrown; }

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
            s.dopplerLevel = 0.6f;
            s.spread = 40f;
            s.volume = volume;
            return s;
        }

        AudioSource Emitter(string name, Vector3 localPos, AudioClip clip, bool loop, float minDist, float maxDist, float volume)
        {
            var go = new GameObject(name);
            go.transform.SetParent(World.Root, false);
            go.transform.localPosition = localPos;
            var s = Source(go, clip, loop, minDist, maxDist, volume * AmbientVolume);
            if (loop) { s.time = Random.Range(0f, clip.length); s.playOnAwake = true; s.Play(); }
            return s;
        }

        void PlaceAmbience()
        {
            _placed = true;
            foreach (var w in World.WaterfallSpots) Emitter("Waterfall Sound", w + Vector3.up * 8f, _waterfall, true, 45f, 1100f, 1f);
            if (Mathf.Abs(World.Recipe.RiverOffset) > 1f)
                for (float z = -120f; z < World.Recipe.ValleyLength; z += 45f)
                    Emitter("River Sound", new Vector3(World.RiverX(z), 0.3f, z), _river, true, 5f, 90f, 0.55f);
            var trees = World.TreeSpots;
            if (trees.Count > 0)
                for (int i = 0; i < 4; i++)
                    Emitter("Wind Sound", trees[(i * 7919) % trees.Count], _wind, true, 20f, 260f, 0.45f);
            // Close wind all around, so the air moves even out in the meadow.
            var near = Source(gameObject, _wind, true, 1f, 50f, 0.18f * AmbientVolume);
            near.spatialBlend = 0f; near.time = 3f; near.Play();
            for (int i = 0; i < Birds && trees.Count > 0; i++)
            {
                var s = Emitter("Bird", trees[(i * 104729 + 31) % trees.Count], _birdCalls[i % _birdCalls.Count], false, 4f, 110f, 0.7f);
                _birdSources.Add(s);
                _birdNext.Add(Time.time + Random.Range(1f, 8f));
            }
            Debug.Log($"[DISX] Audio: {World.WaterfallSpots.Count} falls, river, wind, {_birdSources.Count} birds");
        }

        void OnThrown(ThrowRelease release, DiscFlight disc)
        {
            if (disc == null) return;
            if (!_whooshes.TryGetValue(disc, out var s) || s == null)
            {
                s = Source(disc.gameObject, _whoosh, true, 0.6f, 40f, 0f);
                s.dopplerLevel = 1.2f;
                _whooshes[disc] = s;
            }
            s.time = Random.Range(0f, _whoosh.length);
            s.Play();
        }

        void Update()
        {
            if (!_placed && World != null && World.IsReady && World.Root != null) PlaceAmbience();

            for (int i = 0; i < _birdSources.Count; i++)
            {
                if (Time.time < _birdNext[i] || _birdSources[i] == null) continue;
                var s = _birdSources[i];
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
                float v = rb != null ? rb.linearVelocity.magnitude : 0f;
                s.volume = Mathf.Clamp01(v / 22f) * 0.9f;
                s.pitch = 0.7f + Mathf.Clamp01(v / 25f) * 0.7f;
            }
        }
    }
}
