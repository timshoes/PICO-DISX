using DiscGolf.Core;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using UnityEngine;

namespace DiscGolf.Course
{
    /// <summary>
    /// Watching the throw, borrowed from TV golf and golf games (EA's PGA Tour has "Follow", which
    /// tracks the ball, and "Pro", which stays with the golfer until it lands, plus a ball tracer):
    /// - Every throw leaves a thin tracer line behind the disc, so you can read its whole flight.
    /// - Disc cam "Follow" (off by default, on the card): you ride behind the disc, a few metres back
    ///   and a little above, looking where it is going; the view eases in and out so there are no
    ///   jolts, the edges of the view darken while you move (a comfort tunnel), you never turn with
    ///   the disc's wobble, only with its path, and you never go faster than the disc. When it lands
    ///   you hang there a moment to see the lie, then glide back to the thrower.
    /// The rig moves, not the world, so the flight physics are untouched.
    /// </summary>
    public class DiscCam : MonoBehaviour
    {
        public enum CamMode { Stay, Follow }
        public static CamMode Mode = CamMode.Stay;
        /// <summary>Out riding with the disc, or on the way back.</summary>
        public static bool Busy { get; private set; }

        [Tooltip("How far behind the disc (m) and how high above its path the view rides.")]
        public float Behind = 4.5f, Above = 1.2f;
        [Tooltip("Seconds to ease out to the disc and back.")]
        public float EaseSeconds = 0.6f;
        public float HoldAfterLanding = 1.0f;
        public Material TracerMaterial;

        ThrowInput _hub;
        Transform _origin;            // the XR origin (what we move)
        Vector3 _home; Quaternion _homeRot;
        DiscFlight _disc;
        float _t, _blend, _landedAt = -1f;
        Vector3 _camPos, _camFwd;
        bool _riding, _returning;
        Transform _tunnel;
        Material _tunnelMat;

        void Start()
        {
            _hub = ThrowInput.Instance != null ? ThrowInput.Instance : FindAnyObjectByType<ThrowInput>();
            if (_hub != null) _hub.Thrown += OnThrown;
        }

        void OnDestroy() { if (_hub != null) _hub.Thrown -= OnThrown; }

        void OnThrown(ThrowRelease r, DiscFlight disc)
        {
            AddTracer(disc);
            if (Mode != CamMode.Follow || XRRig.Instance == null) return;
            _origin = XRRig.Instance.Origin != null ? XRRig.Instance.Origin.transform : XRRig.Instance.transform;
            if (!_riding && !_returning) { _home = _origin.position; _homeRot = _origin.rotation; }
            _disc = disc;
            _riding = true; _returning = false; _landedAt = -1f; _blend = 0f;
            Vector3 head = XRRig.Instance.HeadPosition;
            _camPos = head;
            _camFwd = Vector3.ProjectOnPlane(r.Velocity, Vector3.up).normalized;
            disc.Landed += OnLanded;
        }

        void OnLanded(DiscFlight d) { d.Landed -= OnLanded; if (d == _disc) _landedAt = Time.time; }

        void AddTracer(DiscFlight disc)
        {
            var flow = GetComponent<HoleFlow>();
            var mat = TracerMaterial != null ? TracerMaterial : flow != null && flow.GlowMaterial != null ? flow.GlowMaterial : SkyAim.LineMaterial;
            if (mat == null || disc.GetComponent<TrailRenderer>() != null) return;
            var tr = disc.gameObject.AddComponent<TrailRenderer>();
            tr.sharedMaterial = mat;
            tr.time = 6f;
            tr.minVertexDistance = 0.4f;
            tr.widthCurve = AnimationCurve.Linear(0f, 0.035f, 1f, 0.01f);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.8f), 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.numCapVertices = 1;
        }

        void LateUpdate()
        {
            Busy = _riding || _returning;
            if (!_riding && !_returning) { ShowTunnel(0f); return; }
            var rig = XRRig.Instance;
            if (rig == null || _origin == null) { _riding = _returning = false; return; }
            Vector3 headOffset = rig.HeadPosition - _origin.position;   // where the head is inside the rig

            if (_riding)
            {
                if (_disc == null || (_landedAt > 0f && Time.time - _landedAt > HoldAfterLanding) || !_disc.gameObject.activeInHierarchy)
                { _riding = false; _returning = true; _blend = 1f; }
                else
                {
                    var rb = _disc.GetComponent<Rigidbody>();
                    Vector3 v = rb != null ? rb.linearVelocity : Vector3.zero;
                    Vector3 flat = Vector3.ProjectOnPlane(v, Vector3.up);
                    if (flat.magnitude > 1.5f) _camFwd = Vector3.Slerp(_camFwd, flat.normalized, 1f - Mathf.Exp(-Time.deltaTime * 2.5f)).normalized;
                    Vector3 want = _disc.transform.position - _camFwd * Behind + Vector3.up * Above;
                    // Ease toward the chase spot; never faster than the disc so it stays ahead.
                    float k = 1f - Mathf.Exp(-Time.deltaTime * 4f);
                    _camPos = Vector3.Lerp(_camPos, want, k);
                    _blend = Mathf.Min(1f, _blend + Time.deltaTime / EaseSeconds);
                }
            }
            else
            {
                _blend = Mathf.Max(0f, _blend - Time.deltaTime / EaseSeconds);
                if (_blend <= 0f) { _returning = false; _origin.SetPositionAndRotation(_home, _homeRot); ShowTunnel(0f); return; }
            }

            // Turn the rig so the player faces along the flight (yaw only), easing in with the blend.
            float e = _blend * _blend * (3f - 2f * _blend);
            float yawHome = _homeRot.eulerAngles.y;
            float headYaw = rig.Head != null ? rig.Head.transform.eulerAngles.y - _origin.eulerAngles.y : 0f;
            float yawRide = Mathf.Atan2(_camFwd.x, _camFwd.z) * Mathf.Rad2Deg - headYaw;
            var rot = Quaternion.Euler(0f, Mathf.LerpAngle(yawHome, yawRide, e), 0f);
            _origin.rotation = rot;
            headOffset = rig.HeadPosition - _origin.position;
            Vector3 target = Vector3.Lerp(_home + headOffset, _camPos, e) - headOffset;
            _origin.position = target;
            ShowTunnel(e);
        }

        /// <summary>Darkened edges while moving: a ring a little in front of the eyes.</summary>
        void ShowTunnel(float amount)
        {
            var rig = XRRig.Instance;
            if (amount <= 0.01f) { if (_tunnel != null) _tunnel.gameObject.SetActive(false); return; }
            if (_tunnel == null)
            {
                var flow = GetComponent<HoleFlow>();
                if (rig == null || rig.Head == null || flow == null || flow.GlowMaterial == null) return;
                var go = new GameObject("Comfort Tunnel");
                go.transform.SetParent(rig.Head.transform, false);
                go.transform.localPosition = new Vector3(0f, 0f, 0.3f);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = Ring(0.13f, 0.5f, 32);
                var mr = go.AddComponent<MeshRenderer>();
                _tunnelMat = new Material(flow.GlowMaterial) { name = "Comfort Tunnel", renderQueue = 4000 };
                _tunnelMat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
                mr.sharedMaterial = _tunnelMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _tunnel = go.transform;
            }
            _tunnel.gameObject.SetActive(true);
            var c = new Color(0f, 0f, 0f, 0.85f * amount);
            if (_tunnelMat.HasProperty("_Color")) _tunnelMat.SetColor("_Color", c);
        }

        /// <summary>A flat ring: transparent in the middle (inner radius), solid at the edge, with vertex alpha fading inward.</summary>
        static Mesh Ring(float inner, float outer, int seg)
        {
            var v = new Vector3[seg * 3]; var col = new Color[seg * 3]; var t = new int[seg * 12];
            float mid = Mathf.Lerp(inner, outer, 0.35f);
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                v[i * 3] = d * inner; v[i * 3 + 1] = d * mid; v[i * 3 + 2] = d * outer;
                col[i * 3] = new Color(1f, 1f, 1f, 0f); col[i * 3 + 1] = Color.white; col[i * 3 + 2] = Color.white;
                int j = (i + 1) % seg;
                for (int r = 0; r < 2; r++)
                {
                    int a0 = i * 3 + r, a1 = i * 3 + r + 1, b0 = j * 3 + r, b1 = j * 3 + r + 1, o = (i * 2 + r) * 6;
                    t[o] = a0; t[o + 1] = b1; t[o + 2] = b0; t[o + 3] = a0; t[o + 4] = a1; t[o + 5] = b1;
                }
            }
            var m = new Mesh { name = "Tunnel" };
            m.vertices = v; m.colors = col; m.triangles = t;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return m;
        }
    }
}
