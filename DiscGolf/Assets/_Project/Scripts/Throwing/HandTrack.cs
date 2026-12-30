using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// The last fraction of a second of the throwing hand: time-stamped positions, turn, grip and the
    /// tilt of the held disc. Speed at any moment comes from a smooth curve fitted through several
    /// samples around that moment, never from the difference between two frames, which jumps about.
    /// Plain data and maths, so recorded throws can be played back through it in the editor.
    /// </summary>
    public class HandTrack
    {
        [Serializable]
        public struct Sample
        {
            /// <summary>Seconds.</summary>
            public double T;
            /// <summary>The point the hand holds the disc by, world space (m).</summary>
            public Vector3 P;
            public Quaternion R;
            public Vector3 DiscUp;
            public float Grip;
            /// <summary>The headset's own estimate of the hand's velocity (m/s), when it gives one.</summary>
            public Vector3 DeviceV;
            public bool HasDeviceV;
        }

        public struct Motion
        {
            public Vector3 Velocity;
            /// <summary>Direction = axis, length = radians per second (Unity's left-handed sense: + about up is clockwise from above).</summary>
            public Vector3 Turn;
            /// <summary>How far the samples lie from the fitted curve (m, root mean square).</summary>
            public float Error;
            public int Used;
        }

        readonly List<Sample> _s = new List<Sample>(128);
        readonly float _keep;

        public HandTrack(float keepSeconds = 0.7f) { _keep = keepSeconds; }

        public int Count => _s.Count;
        public Sample this[int i] => _s[i];
        public Sample Last => _s[_s.Count - 1];
        public IReadOnlyList<Sample> Samples => _s;
        public void Clear() => _s.Clear();

        public void Add(Sample s)
        {
            if (_s.Count > 0 && s.T <= Last.T + 1e-5) return;
            _s.Add(s);
            while (_s.Count > 2 && s.T - _s[0].T > _keep) _s.RemoveAt(0);
        }

        /// <summary>
        /// A sample that does not belong to the movement around it: tracking jumped there and back.
        /// </summary>
        public bool Glitch(int i)
        {
            if (_s.Count < 4) return false;
            Vector3 expected;
            float room;
            if (i > 0 && i < _s.Count - 1)
            {
                var a = _s[i - 1]; var b = _s[i + 1];
                double span = b.T - a.T;
                if (span > 0.12) return false;
                expected = Vector3.Lerp(a.P, b.P, (float)((_s[i].T - a.T) / span));
                room = 0.03f + 0.25f * Vector3.Distance(a.P, b.P);
                // Next to a glitch the neighbours are wrong, not this sample: ask the sample beyond.
                if (Vector3.Distance(_s[i].P, expected) <= room) return false;
                if (i >= 2 && Fits(i, i - 1, i - 2)) return false;
                if (i <= _s.Count - 3 && Fits(i, i + 1, i + 2)) return false;
                return true;
            }
            return i == 0 ? !Fits(0, 1, 2) : !Fits(i, i - 1, i - 2);
        }

        /// <summary>Does sample i lie where samples b and c, carried on in a straight line, would put it?</summary>
        bool Fits(int i, int b, int c)
        {
            double h = _s[b].T - _s[c].T;
            if (Math.Abs(h) < 1e-5) return true;
            Vector3 v = (_s[b].P - _s[c].P) / (float)h;
            Vector3 at = _s[b].P + v * (float)(_s[i].T - _s[b].T);
            return Vector3.Distance(at, _s[i].P) < 0.05f + 0.35f * Vector3.Distance(_s[b].P, _s[c].P);
        }

        /// <summary>
        /// Velocity and turn at a moment, from a least-squares curve through the samples within
        /// <paramref name="half"/> seconds of it. False when too few good samples are near.
        /// </summary>
        public bool TryMotion(double at, float half, out Motion m)
        {
            m = default;
            int first = -1, last = -1, n = 0;
            // Sums for position = a + b x + c x², x = (t - at) / half, weighted toward the moment.
            double s0 = 0, s1 = 0, s2 = 0, s3 = 0, s4 = 0;
            Vector3 p0 = Vector3.zero, p1 = Vector3.zero, p2 = Vector3.zero;
            // Near the end of the record there are fewer samples after the moment: reach further back.
            double end = _s.Count > 0 ? Last.T : at;
            double back = half + Math.Max(0.0, half - (end - at)) * 0.6;
            double start = _s.Count > 0 ? _s[0].T : at;
            double ahead = half + Math.Max(0.0, half - (at - start)) * 0.6;
            Vector3 origin = Vector3.zero;
            for (int i = 0; i < _s.Count; i++)
            {
                double dt = _s[i].T - at;
                if (dt < -back - 1e-6 || dt > ahead + 1e-6 || Glitch(i)) continue;
                if (n == 0) origin = _s[i].P;
                double x = dt / half, w = 1.0 / (1.0 + x * x);
                Vector3 p = _s[i].P - origin;
                s0 += w; s1 += w * x; s2 += w * x * x; s3 += w * x * x * x; s4 += w * x * x * x * x;
                p0 += p * (float)w; p1 += p * (float)(w * x); p2 += p * (float)(w * x * x);
                if (first < 0) first = i;
                last = i;
                n++;
            }
            if (n < 3 || last == first) return false;
            Vector3 a, b, c = Vector3.zero;
            double det = s0 * (s2 * s4 - s3 * s3) - s1 * (s1 * s4 - s2 * s3) + s2 * (s1 * s3 - s2 * s2);
            if (n >= 4 && Math.Abs(det) > 1e-9)
            {
                double i00 = s2 * s4 - s3 * s3, i01 = s2 * s3 - s1 * s4, i02 = s1 * s3 - s2 * s2;
                double i11 = s0 * s4 - s2 * s2, i12 = s1 * s2 - s0 * s3, i22 = s0 * s2 - s1 * s1;
                a = (p0 * (float)i00 + p1 * (float)i01 + p2 * (float)i02) / (float)det;
                b = (p0 * (float)i01 + p1 * (float)i11 + p2 * (float)i12) / (float)det;
                c = (p0 * (float)i02 + p1 * (float)i12 + p2 * (float)i22) / (float)det;
            }
            else
            {
                double d2 = s0 * s2 - s1 * s1;
                if (Math.Abs(d2) < 1e-9) return false;
                a = (p0 * (float)s2 - p1 * (float)s1) / (float)d2;
                b = (p1 * (float)s0 - p0 * (float)s1) / (float)d2;
            }
            m.Velocity = b / half;
            float err = 0f;
            for (int i = first; i <= last; i++)
            {
                if (Glitch(i)) continue;
                float x = (float)((_s[i].T - at) / half);
                err += (_s[i].P - origin - (a + b * x + c * (x * x))).sqrMagnitude;
            }
            m.Error = Mathf.Sqrt(err / n);
            m.Used = n;
            Quaternion q = _s[last].R * Quaternion.Inverse(_s[first].R);
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            q.ToAngleAxis(out float deg, out Vector3 axis);
            if (!float.IsNaN(axis.x) && !float.IsInfinity(axis.x) && deg > 0.01f)
                m.Turn = axis.normalized * (deg * Mathf.Deg2Rad / (float)(_s[last].T - _s[first].T));
            return true;
        }

        /// <summary>The headset's own velocity estimate, averaged close to a moment.</summary>
        public bool TryDeviceVelocity(double at, float half, out Vector3 v)
        {
            v = Vector3.zero; int n = 0;
            foreach (var s in _s) if (s.HasDeviceV && Math.Abs(s.T - at) <= half) { v += s.DeviceV; n++; }
            if (n == 0) return false;
            v /= n;
            return true;
        }

        /// <summary>Fastest moment between two times. False when there is not enough data.</summary>
        public bool TryPeak(double from, double to, float half, out double when, out float speed)
        {
            when = to; speed = 0f; bool any = false;
            for (int i = 0; i < _s.Count; i++)
            {
                if (_s[i].T < from - 1e-6 || _s[i].T > to + 1e-6 || !TryMotion(_s[i].T, half, out var m)) continue;
                any = true;
                if (m.Velocity.magnitude > speed) { speed = m.Velocity.magnitude; when = _s[i].T; }
            }
            return any;
        }

        public int IndexAt(double t)
        {
            int best = 0;
            for (int i = 1; i < _s.Count; i++) if (Math.Abs(_s[i].T - t) < Math.Abs(_s[best].T - t)) best = i;
            return best;
        }
    }
}
