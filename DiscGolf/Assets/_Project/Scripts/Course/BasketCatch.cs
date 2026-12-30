using System.Collections;
using System.Collections.Generic;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using UnityEngine;

namespace DiscGolf.Course
{
    /// <summary>
    /// Makes the basket catch discs. Each physics step, every loose disc's path since the last step
    /// is checked against the chains (a cylinder around the pole). A disc that enters slowly enough
    /// is caught and set in the tray; a very fast one is slowed by the chains and carries on, like a
    /// real blow-through. Checking the path, not a trigger, means fast putts can't skip the chains.
    /// </summary>
    public class BasketCatch : MonoBehaviour
    {
        [Tooltip("Radius of the chain zone around the pole (m).")]
        public float ChainRadius = 0.33f;   // tray radius (66 cm across); chains hang inside it
        [Tooltip("Height range of the chain zone above the basket's origin (m): tray top to band.")]
        public float ZoneBottom = 0.60f;   // inside the tray (tray 58-81 cm)
        public float ZoneTop = 1.32f;      // bottom of the band (chains 81-132 cm)
        [Tooltip("Discs entering faster than this blow through the chains (m/s).")]
        public float BlowThroughSpeed = 16f;
        [Tooltip("How much speed a blow-through keeps.")]
        public float BlowThroughKeep = 0.35f;
        [Tooltip("Where caught discs rest, above the basket's origin (m).")]
        public float TrayHeight = 0.61f;

        public event System.Action<DiscFlight> Caught;
        /// <summary>A disc hit the chains (caught or blown through), at this speed (m/s).</summary>
        public event System.Action<DiscFlight, float> Rattled;

        void Awake() { if (GetComponent<BasketChains>() == null) gameObject.AddComponent<BasketChains>(); }

        readonly Dictionary<DiscFlight, Vector3> _last = new Dictionary<DiscFlight, Vector3>();
        readonly List<DiscFlight> _gone = new List<DiscFlight>();
        readonly HashSet<DiscFlight> _blown = new HashSet<DiscFlight>();
        ThrowInput _hub;

        void OnEnable()
        {
            _hub = ThrowInput.Instance != null ? ThrowInput.Instance : FindAnyObjectByType<ThrowInput>();
            if (_hub != null) _hub.Thrown += OnThrown;
        }

        void OnDisable()
        {
            if (_hub != null) _hub.Thrown -= OnThrown;
            _last.Clear();
            _blown.Clear();
        }

        void OnThrown(ThrowRelease release, DiscFlight disc)
        {
            _last[disc] = disc.transform.position;
            _blown.Remove(disc);
        }

        void FixedUpdate()
        {
            _gone.Clear();
            foreach (var kv in _last)
            {
                var disc = kv.Key;
                if (disc == null || !disc.IsLoose) { _gone.Add(disc); continue; }
                Vector3 now = disc.transform.position;
                var rb = disc.GetComponent<Rigidbody>();
                Vector3 vel = rb != null ? rb.linearVelocity : Vector3.zero;
                // Check where the disc went since the last step, and where it is about to go this
                // step: without the look-ahead, the pole or band can bounce a centre hit back out
                // before the path ever shows it inside the chains.
                Vector3 next = now + vel * (Time.fixedDeltaTime * 1.5f);
                if (!_blown.Contains(disc) && (PathEntersChains(kv.Value, now) || PathEntersChains(now, next)))
                {
                    float speed = vel.magnitude;
                    if (speed > BlowThroughSpeed)
                    {
                        disc.Slow(BlowThroughKeep);
                        _blown.Add(disc);
                        Debug.Log($"[DISX] Chains: blow-through at {speed:0.0} m/s");
                        Rattled?.Invoke(disc, speed);
                    }
                    else
                    {
                        _gone.Add(disc);
                        CatchDisc(disc, now, speed);
                        continue;
                    }
                }
                _pending.Add((disc, now));
            }
            foreach (var p in _pending) _last[p.disc] = p.pos;
            _pending.Clear();
            foreach (var d in _gone) _last.Remove(d);
        }

        readonly List<(DiscFlight disc, Vector3 pos)> _pending = new List<(DiscFlight, Vector3)>();

        bool PathEntersChains(Vector3 from, Vector3 to)
        {
            Vector3 axis = transform.position;
            float step = 0.05f;
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / step));
            for (int i = 0; i <= n; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, i / (float)n);
                float y = p.y - axis.y;
                if (y < ZoneBottom || y > ZoneTop) continue;
                float dx = p.x - axis.x, dz = p.z - axis.z;
                if (dx * dx + dz * dz <= ChainRadius * ChainRadius) return true;
            }
            return false;
        }

        void CatchDisc(DiscFlight disc, Vector3 at, float speed)
        {
            // Rest in the tray on the side the disc came in, tilted a little, like a real catch.
            Vector3 c = transform.position;
            Vector3 side = Vector3.ProjectOnPlane(at - c, Vector3.up);
            side = side.sqrMagnitude > 1e-4f ? side.normalized * 0.14f : Vector3.zero;
            Vector3 rest = c + Vector3.up * TrayHeight + side;
            Quaternion rot = Quaternion.AngleAxis(12f, Vector3.Cross(Vector3.up, side.sqrMagnitude > 0f ? side : Vector3.forward));
            disc.Catch(rest, rot);
            if (isActiveAndEnabled) StartCoroutine(Settle(disc));
            Debug.Log($"[DISX] Chains: caught at {speed:0.0} m/s");
            Caught?.Invoke(disc);
            Rattled?.Invoke(disc, speed);
        }

        /// <summary>
        /// The caught disc drops the last few centimetres into the tray and settles with a small
        /// bounce, instead of appearing there. Only the visible disc moves; the body stays put.
        /// </summary>
        IEnumerator Settle(DiscFlight disc)
        {
            var v = disc != null ? disc.Visual : null;
            if (v == null) yield break;
            Vector3 home = v.localPosition;
            for (float t = 0f; t < 0.45f; t += Time.deltaTime)
            {
                if (v == null) yield break;
                float y = 0.05f * Mathf.Exp(-9f * t) * Mathf.Abs(Mathf.Cos(t * 18f));
                v.localPosition = home + Vector3.up * y;
                yield return null;
            }
            if (v != null) v.localPosition = home;
        }
    }
}
