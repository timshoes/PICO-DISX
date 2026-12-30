using System.Collections.Generic;
using DiscGolf.Core;
using DiscGolf.Flight;
using UnityEngine;
using UnityEngine.XR;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// A few plain lines beside your view after each throw: how fast, how it was tilted, when you let
    /// go and how far it went. It also says why a throw didn't count, and gives the two safety notes
    /// (wrist strap, edge of the play area). Hidden once the next disc is in the hand.
    /// </summary>
    public class ThrowReadout : MonoBehaviour
    {
        public static bool Show = true;

        ThrowInput _hub;
        TextMesh _text;
        ThrowRelease _r;
        DiscFlight _disc;
        float _hideAt;
        bool _strapSaid, _wasHolding;
        static readonly List<Vector3> s_Edge = new List<Vector3>();
        static readonly List<XRInputSubsystem> s_Inputs = new List<XRInputSubsystem>();

        void OnEnable()
        {
            _hub = GetComponent<ThrowInput>();
            _hub.Thrown += OnThrown;
            _hub.Landed += OnLanded;
            _hub.Notice += OnNotice;
        }

        void OnDisable()
        {
            _hub.Thrown -= OnThrown;
            _hub.Landed -= OnLanded;
            _hub.Notice -= OnNotice;
        }

        void OnThrown(ThrowRelease r, DiscFlight disc)
        {
            if (r.Source == ThrowInputMode.Caddie) return;
            _r = r; _disc = disc;
            Put(Lines(null), 20f);
        }

        void OnLanded(DiscFlight disc)
        {
            if (disc != _disc) return;
            _disc = null;
            if (_text != null && _text.gameObject.activeSelf) { _text.text = Lines(disc); _hideAt = Time.time + 12f; }
        }

        void OnNotice(string message) => Put(message, 5f);

        string Lines(DiscFlight landed)
        {
            string tilt = Mathf.Abs(_r.HyzerDegrees) < 3f ? "flat" : $"{Mathf.Abs(_r.HyzerDegrees):0}° {(_r.HyzerDegrees > 0f ? "hyzer (outer edge down)" : "anhyzer (outer edge up)")}";
            float climb = Mathf.Asin(Mathf.Clamp(_r.Velocity.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            float late = _r.LateBy * 1000f;
            string timing = late > 60f ? $"{late:0} ms late (counted at your fastest point)" : late < -15f ? $"{-late:0} ms before your fastest point" : "right on time";
            string far = landed != null ? $"<b>{landed.HorizontalDistance:0} m</b>  ({landed.HorizontalDistance * 3.281f:0} ft)" : "<b>...</b>";
            return $"{far}\nHand speed  {_r.RawVelocity.magnitude:0.0} m/s  ({_r.RawVelocity.magnitude * 2.237f:0} mph)\n{_r.Type}, tilt  {tilt}\n" +
                   $"Height  {Mathf.Abs(climb):0}° {(climb >= 0f ? "up" : "down")}\nSpin  {Mathf.Abs(_r.SpinRps) * 60f:0} rpm" +
                   (_r.WobbleDegrees > 1.5f ? $", wobble {_r.WobbleDegrees:0}°" : "") + $"\nLet go  {timing}";
        }

        void Update()
        {
            bool holding = _hub.ActiveSource != null && _hub.ActiveSource.IsBusy && _hub.ActiveSource.Mode != ThrowInputMode.Caddie;
            if (holding && !_wasHolding)
            {
                Hide();
                bool controller = _hub.ActiveSource.Mode == ThrowInputMode.Controller;
                if (NearEdge()) Put("You are near the edge of your play area.\nStep toward the middle before you swing.", 5f);
                else if (controller && !_strapSaid) Put("Put the wrist strap on, and check there is\nroom around you to swing.", 6f);
                if (controller) _strapSaid = true;
            }
            _wasHolding = holding;
            if (_text != null && _text.gameObject.activeSelf && Time.time > _hideAt) Hide();
        }

        /// <summary>Is the player within an arm's length of the edge of the headset's play area?</summary>
        static bool NearEdge()
        {
            var rig = XRRig.Instance;
            if (rig == null || rig.TrackingSpace == null) return false;
            SubsystemManager.GetSubsystems(s_Inputs);
            foreach (var s in s_Inputs)
            {
                if (!s.running || !s.TryGetBoundaryPoints(s_Edge) || s_Edge.Count < 3) continue;
                Vector3 h = rig.TrackingSpace.InverseTransformPoint(rig.HeadPosition);
                var head = new Vector2(h.x, h.z);
                float nearest = float.MaxValue;
                for (int i = 0; i < s_Edge.Count; i++)
                {
                    Vector3 p = s_Edge[i], q = s_Edge[(i + 1) % s_Edge.Count];
                    Vector2 a = new Vector2(p.x, p.z), ab = new Vector2(q.x, q.z) - a;
                    float t = Mathf.Clamp01(Vector2.Dot(head - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    nearest = Mathf.Min(nearest, Vector2.Distance(head, a + ab * t));
                }
                return nearest < 0.7f;
            }
            return false;
        }

        void Put(string message, float seconds)
        {
            var rig = XRRig.Instance;
            if (!Show || rig == null || rig.Head == null || string.IsNullOrEmpty(message)) return;
            if (_text == null)
            {
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                var go = new GameObject("Throw Readout");
                _text = go.AddComponent<TextMesh>();
                _text.font = font;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                _text.fontSize = 64;
                _text.characterSize = 0.0085f;
                _text.anchor = TextAnchor.UpperLeft;
                _text.richText = true;
                _text.color = Color.white;
            }
            // Beside and a little below the view, still in the world, so it never covers the disc.
            Vector3 fwd = rig.BodyForward, right = rig.BodyRight;
            Vector3 at = rig.HeadPosition + fwd * 1.7f + right * 0.45f - Vector3.up * 0.15f;
            _text.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - rig.HeadPosition, Vector3.up));
            _text.text = message;
            _text.gameObject.SetActive(true);
            _hideAt = Time.time + seconds;
        }

        void Hide() { if (_text != null) _text.gameObject.SetActive(false); }
    }
}
