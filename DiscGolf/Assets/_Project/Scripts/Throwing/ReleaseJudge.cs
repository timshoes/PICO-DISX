using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Decides when a held disc leaves the hand, for hands and controllers alike, so the player
    /// never has to time a button or a finger to the millisecond.
    ///
    /// The release is the first of:
    /// 1. Apex: a strong forward swing lets go by itself at its fastest point, as it does in real
    ///    disc golf when the arm out-pulls the grip. The stronger the swing, the closer to the very
    ///    peak it lets go. The reach-back never counts (it moves away from the target), nor does a
    ///    swing that has not come forward far enough, nor the first moment after a grab.
    /// 2. Opening: the grip starting to open during a fast forward swing (no need to open fully).
    /// 3. Opened: the grip fully open (a gentle putt or a toss), carried at the swing's recent peak.
    /// 4. Lost: tracking dropping out in the fast part of a swing (hand tracking often does).
    ///
    /// Velocity and tilt always come from the swing's fastest forward moment just before the
    /// release, not the instant the decision is made, so a release that is decided a little late
    /// still flies the way the arm threw it.
    ///
    /// Pure logic with no Unity objects, so the editor self test can feed it recorded or
    /// simulated swings.
    /// </summary>
    [System.Serializable]
    public class ReleaseJudge
    {
        // ------------------------------------------------------------------ tuning
        /// <summary>A forward swing at least this fast (m/s at the hand) lets go by itself at its apex.</summary>
        public float ApexSpeed = 5.5f;
        /// <summary>At <see cref="ApexSpeed"/> the hand must slow to this fraction of its peak first...</summary>
        public float ApexDropSlow = 0.7f;
        /// <summary>...and at <see cref="ApexSpeedFull"/> or faster, only to this fraction (it lets go right at the peak).</summary>
        public float ApexDropFast = 0.9f;
        public float ApexSpeedFull = 11f;
        /// <summary>How far the hand must come forward from the back of the reach-back first (m).</summary>
        public float MinForwardTravel = 0.3f;
        /// <summary>No release by itself for this long after taking the disc (s).</summary>
        public float GrabSettle = 0.3f;
        /// <summary>During a forward swing faster than <see cref="OpeningSpeed"/>, a grip below this counts as letting go.</summary>
        public float OpeningGrip = 0.85f;
        public float OpeningSpeed = 3f;
        /// <summary>Speeds above this between two samples are tracking glitches (m/s).</summary>
        public float MaxSpeed = 22f;
        /// <summary>Seconds of motion used for the release velocity.</summary>
        public float VelocityWindow = 0.1f;
        /// <summary>How far back a late release looks for the swing's fastest moment (s).</summary>
        public float PeakLookback = 0.22f;
        /// <summary>The release speed is the filtered hand speed within this many seconds of the release moment.</summary>
        public float ReleaseSpan = 0.02f;
        /// <summary>A swing faster than this throws when tracking drops (m/s).</summary>
        public float LostSpeed = 5f;
        /// <summary>Allow the apex release at all (a setting for players who want full control).</summary>
        public bool AutoApex = true;

        // ------------------------------------------------------------------ state
        readonly VelocityWindow _window = new VelocityWindow();
        readonly List<(double t, Vector3 up)> _ups = new List<(double, Vector3)>(64);
        double _grabTime;
        float _rearmost;        // the farthest back the hand has been, along the throw direction
        bool _hasRear;

        public enum Kind { None, Apex, Opening, Opened, Lost }

        public struct Decision
        {
            public Kind Kind;
            /// <summary>When the disc left the hand (the swing's fastest moment for a late decision).</summary>
            public double Time;
            public Vector3 Velocity;
            /// <summary>The disc's up direction at <see cref="Time"/> (its tilt as it left the hand).</summary>
            public Vector3 DiscUp;
            public bool HasVelocity;
            public float PeakSpeed;
            public string Reason => Kind switch
            {
                Kind.Apex => "apex of the swing",
                Kind.Opening => "grip opening mid-swing",
                Kind.Opened => "grip opened",
                Kind.Lost => "tracking lost mid-swing",
                _ => "-",
            };
        }

        public VelocityWindow Window => _window;

        public void Begin(double now)
        {
            _window.Clear();
            _ups.Clear();
            _grabTime = now;
            _hasRear = false;
        }

        /// <summary>Record one tracked frame of the held disc.</summary>
        public void Add(double now, Vector3 grabPoint, Vector3 discUp, Vector3 bodyForward)
        {
            _window.Add(now, grabPoint);
            _ups.Add((now, discUp));
            while (_ups.Count > 2 && now - _ups[0].t > 0.6) _ups.RemoveAt(0);
            float along = Vector3.Dot(Flat(grabPoint), Flat(bodyForward).normalized);
            if (!_hasRear || along < _rearmost) { _rearmost = along; _hasRear = true; }
        }

        /// <summary>
        /// Decide for this frame. <paramref name="gripOpen"/> is the latched "fully open" state,
        /// <paramref name="grip"/> the raw 0..1 grip, <paramref name="tracked"/> false when the
        /// hand or controller is not tracked this frame (no sample was added).
        /// </summary>
        public Decision Step(double now, bool tracked, float grip, bool gripOpen, Vector3 bodyForward, Vector3 grabPoint)
        {
            var none = new Decision { Kind = Kind.None };
            float swingPeak = _window.SmoothedPeak(now, 0.3f, MaxSpeed, out double peakTime);
            bool settled = now - _grabTime >= GrabSettle;

            if (!tracked)
            {
                float p = _window.SmoothedPeak(now, 0.25f, MaxSpeed, out double pt);
                if (settled && p >= LostSpeed && Forward(pt, bodyForward)) return Make(Kind.Lost, pt);
                return none;
            }

            if (gripOpen) return Late(Kind.Opened, now, bodyForward);

            if (OpeningGrip > 0f && grip < OpeningGrip)
            {
                float fast = _window.SmoothedPeak(now, 0.12f, MaxSpeed, out double ft);
                if (fast >= OpeningSpeed && Forward(ft, bodyForward)) return Late(Kind.Opening, now, bodyForward);
            }

            if (AutoApex && settled && swingPeak >= ApexSpeed && now - peakTime > 0.008 && Forward(peakTime, bodyForward))
            {
                float along = Vector3.Dot(Flat(grabPoint), Flat(bodyForward).normalized);
                if (_hasRear && along - _rearmost >= MinForwardTravel)
                {
                    float current = _window.SmoothedPeak(now, 0.03f, MaxSpeed, out _);
                    float k = Mathf.InverseLerp(ApexSpeed, ApexSpeedFull, swingPeak);
                    float drop = Mathf.Lerp(ApexDropSlow, ApexDropFast, k);
                    if (current < swingPeak * drop) return Make(Kind.Apex, peakTime);
                }
            }
            return none;
        }

        /// <summary>A release decided now: carry the speed of the fastest forward moment just before.</summary>
        Decision Late(Kind kind, double now, Vector3 bodyForward)
        {
            var d = Make(kind, now);
            float peak = _window.SmoothedPeak(now, PeakLookback, MaxSpeed, out double pt);
            if (peak > 1.5f && Forward(pt, bodyForward) &&
                true)
            {
                var dp = Make(kind, pt);
                if (dp.HasVelocity && (!d.HasVelocity || dp.Velocity.magnitude > d.Velocity.magnitude)) d = dp;
            }
            return d;
        }

        Decision Make(Kind kind, double at)
        {
            bool ok = _window.TryEstimate(at, VelocityWindow, MaxSpeed, out var v, out float peak);
            // The window average reads low on a short, sharp swing: use the filtered speed right at
            // the release moment when it is faster.
            if (_window.SmoothedVelocity(at, ReleaseSpan, MaxSpeed, out var vs) && vs.magnitude > v.magnitude) { v = vs; ok = true; }
            return new Decision { Kind = kind, Time = at, Velocity = v, HasVelocity = ok, PeakSpeed = peak, DiscUp = UpAt(at) };
        }

        Vector3 UpAt(double t)
        {
            if (_ups.Count == 0) return Vector3.up;
            var best = _ups[_ups.Count - 1];
            foreach (var u in _ups) if (u.t <= t) best = u; else break;
            return best.up;
        }

        /// <summary>The swing around <paramref name="at"/> heads toward the target, not back into the reach-back.</summary>
        public bool Forward(double at, Vector3 bodyForward)
        {
            if (!_window.TryEstimate(at, VelocityWindow, MaxSpeed, out var v, out _)) return false;
            Vector3 flat = Flat(v);
            return flat.magnitude > 1e-3f && Vector3.Dot(flat.normalized, Flat(bodyForward).normalized) > 0.5f;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
