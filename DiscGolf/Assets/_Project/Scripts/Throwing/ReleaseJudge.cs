using System;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Decides when a held disc leaves the hand and how it was moving at that moment.
    ///
    /// The player lets go: by easing off the grip button, or by opening the thumb and fingers. The
    /// buttons and the cameras notice that late, so the exact moment is found afterwards:
    /// 1. Where the grip began its final fall (the fingers started to open).
    /// 2. From there, the hand's fastest point in the same swing, up to <see cref="LookBack"/> earlier.
    ///    People let go a little after the fastest point, and a disc really slips out at that point.
    /// Direction and speed are the hand's own path there. Nothing is boosted, and nothing steers it.
    ///
    /// If the movement around that moment is not trustworthy (tracking lost, a jump, an impossible
    /// speed) the decision says so, and the disc stays with the player instead of flying somewhere odd.
    ///
    /// Options, off by default: <see cref="SelfRelease"/> lets a strong swing go by itself at its peak.
    ///
    /// Pure logic with no scene objects, so tests and recorded throws can run through it.
    /// </summary>
    [Serializable]
    public class ReleaseJudge
    {
        [Tooltip("How long before the fingers open the fastest point of the swing may lie (s).")]
        public float LookBack = 0.12f;
        [Tooltip("Half the stretch of movement the speed is fitted over (s).")]
        public float FitHalf = 0.033f;
        [Tooltip("A hand cannot move faster than this (m/s): above it, tracking jumped.")]
        public float FastestHand = 25f;
        [Tooltip("The newest good sample may be this old when the disc is let go out of sight (s).")]
        public float StaleAfter = 0.12f;
        [Tooltip("Bare hands: a swing faster than this (m/s) throws when tracking drops. 0 = never.")]
        public float LostSpeed = 0f;
        [Tooltip("Option: a strong forward swing lets go by itself at its fastest point.")]
        public bool SelfRelease = false;
        [Tooltip("Self-release only for swings faster than this (m/s).")]
        public float SelfReleaseSpeed = 5.5f;

        const float Settle = 0.3f;          // s after taking the disc before anything can self-release
        const float MinForwardTravel = 0.3f;

        readonly HandTrack _track = new HandTrack();
        double _grabTime;
        float _rearmost;
        bool _hasRear;

        public enum Kind { None, LetGo, Lost, Self }

        public struct Decision
        {
            public Kind Kind;
            /// <summary>When the disc left the hand.</summary>
            public double Time;
            /// <summary>When the fingers began to open, and when that was noticed.</summary>
            public double Opened, Noticed;
            public Vector3 Velocity;
            public Vector3 Position;
            /// <summary>Radians per second about the axis.</summary>
            public Vector3 Turn;
            public Vector3 DiscUp;
            public float FitError;
            /// <summary>Empty when the movement can be trusted; otherwise what went wrong, for the player.</summary>
            public string Problem;
            public bool Ok => Kind != Kind.None && string.IsNullOrEmpty(Problem);
            /// <summary>How long after the fastest point the fingers opened (s, negative = before).</summary>
            public float LateBy => (float)(Opened - Time);
            public string Reason => Kind switch
            {
                Kind.LetGo => "let go",
                Kind.Lost => "tracking lost mid-swing",
                Kind.Self => "self-release",
                _ => "-",
            };
        }

        public HandTrack Track => _track;

        public void Begin(double now)
        {
            _track.Clear();
            _grabTime = now;
            _hasRear = false;
        }

        public void Add(HandTrack.Sample s, Vector3 bodyForward)
        {
            _track.Add(s);
            float along = Vector3.Dot(s.P, Flat(bodyForward).normalized);
            if (!_hasRear || along < _rearmost) { _rearmost = along; _hasRear = true; }
        }

        /// <param name="tracked">False when the hand or controller has no position this frame.</param>
        /// <param name="gripOpen">The grip has opened (only true when the grip itself can be trusted).</param>
        public Decision Step(double now, bool tracked, bool gripOpen, Vector3 bodyForward)
        {
            if (gripOpen) return LetGo(now);
            if (!tracked)
            {
                if (LostSpeed > 0f && now - _grabTime >= Settle && _track.TryPeak(now - 0.25, now, FitHalf, out var pt, out float p)
                    && p >= LostSpeed && _track.TryMotion(pt, FitHalf, out var pm) && Forward(pm.Velocity, bodyForward))
                    return Make(Kind.Lost, pt, pt, now);
                return default;
            }
            if (SelfRelease && now - _grabTime >= Settle && _track.Count > 4)
            {
                if (!_track.TryPeak(now - 0.3, now, FitHalf, out var pt, out float peak) || peak < SelfReleaseSpeed) return default;
                if (now - pt < 0.008 || !_track.TryMotion(now, FitHalf, out var cur) || !_track.TryMotion(pt, FitHalf, out var pm)) return default;
                float along = Vector3.Dot(_track.Last.P, Flat(bodyForward).normalized);
                float drop = Mathf.Lerp(0.7f, 0.9f, Mathf.InverseLerp(5.5f, 11f, peak));
                if (along - _rearmost >= MinForwardTravel && Forward(pm.Velocity, bodyForward) && cur.Velocity.magnitude < peak * drop)
                    return Make(Kind.Self, pt, pt, now);
            }
            return default;
        }

        /// <summary>Samples further apart than this (s) are too few to measure a throw (under 20 a second).</summary>
        public const double SlowestSamples = 0.05;

        Decision LetGo(double now)
        {
            // Seconds between the last few samples: a stuttering headset can't show a swing.
            int n = Mathf.Min(_track.Count, 9);
            double gap = n >= 4 ? (_track.Last.T - _track[_track.Count - n].T) / (n - 1) : 0;
            if (gap > SlowestSamples)
                return new Decision { Kind = Kind.LetGo, Time = now, Opened = now, Noticed = now, DiscUp = Vector3.up, Problem = "The headset is running too slowly to measure\nthis throw. The disc is still with you." };
            if (_track.Count < 4 && _track.Count > 0 && now - _track.Last.T <= StaleAfter)
                return new Decision { Kind = Kind.LetGo, Time = now, Opened = now, Noticed = now, DiscUp = Vector3.up, Problem = "Grip again to take the disc." };
            if (_track.Count < 4 || now - _track.Last.T > StaleAfter)
                return new Decision { Kind = Kind.LetGo, Time = now, Opened = now, Noticed = now, DiscUp = Vector3.up, Problem = "Lost sight of your hand. The disc is still with you." };

            // Where the grip began its final fall.
            int open = _track.Count - 1;
            while (open > 0 && now - _track[open].T < 0.15 &&
                   (_track[open - 1].Grip > _track[open].Grip + 0.01f || (open > 1 && _track[open - 2].Grip > _track[open].Grip + 0.02f))) open--;
            double opened = _track[open].T;

            // The fastest point of the same swing: walk back from there while the hand keeps heading
            // the same way, so a reach-back is never mistaken for the throw.
            double best = opened; float bestScore = 0f;
            Vector3 heading = Vector3.zero;
            for (int i = open; i >= 0 && opened - _track[i].T <= LookBack + 1e-6; i--)
            {
                if (_track.Glitch(i) || !_track.TryMotion(_track[i].T, FitHalf, out var m)) continue;
                float speed = m.Velocity.magnitude;
                if (heading != Vector3.zero && Vector3.Dot(heading, m.Velocity) <= 0f) break;
                if (speed > 1f) heading = m.Velocity;
                float score = speed * (1f - 0.25f * (float)(opened - _track[i].T) / LookBack);
                if (score > bestScore) { bestScore = score; best = _track[i].T; }
            }
            // And while the fingers were opening.
            for (int i = open + 1; i < _track.Count; i++)
            {
                if (_track.Glitch(i) || !_track.TryMotion(_track[i].T, FitHalf, out var m)) continue;
                if (heading != Vector3.zero && Vector3.Dot(heading, m.Velocity) <= 0f) break;
                if (m.Velocity.magnitude > bestScore) { bestScore = m.Velocity.magnitude; best = _track[i].T; }
            }
            return Make(Kind.LetGo, best, opened, now);
        }

        Decision Make(Kind kind, double at, double opened, double now)
        {
            var d = new Decision { Kind = kind, Time = at, Opened = opened, Noticed = now, DiscUp = Vector3.up };
            if (!_track.TryMotion(at, FitHalf, out var m)) { d.Problem = "Lost sight of your hand. The disc is still with you."; return d; }
            var s = _track[_track.IndexAt(at)];
            d.Velocity = m.Velocity; d.Turn = m.Turn; d.FitError = m.Error; d.Position = s.P; d.DiscUp = s.DiscUp;
            float speed = m.Velocity.magnitude;
            // The headset measures the hand's velocity too (it has motion sensors): when the two agree
            // roughly, the average is steadier than either.
            if (_track.TryDeviceVelocity(at, 0.012f, out var dv) && (dv - m.Velocity).magnitude < Mathf.Max(0.6f, speed * 0.3f))
                d.Velocity = (dv + m.Velocity) * 0.5f;
            if (speed > FastestHand || m.Error > 0.02f + speed * 0.004f)
                d.Problem = "Tracking jumped during that swing. The disc is still with you.";
            return d;
        }

        static bool Forward(Vector3 v, Vector3 bodyForward)
        {
            Vector3 f = Flat(v);
            return f.magnitude > 1e-3f && Vector3.Dot(f.normalized, Flat(bodyForward).normalized) > 0.5f;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
