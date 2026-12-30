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
                if (i >= 3 && Fits(i, i - 2, i - 3)) return false;
                if (i <= _s.Count - 4 && Fits(i, i + 2, i + 3)) return false;
                return true;
            }
            return i == 0 ? !Fits(0, 1, 2) && !Fits(0, 2, 3)
                          : !Fits(i, i - 1, i - 2) && !(i >= 3 && Fits(i, i - 2, i - 3));
        }

        /// <summary>Does sample i lie where samples b and c, carried on in a straight line, would put it?</summary>
        bool Fits(int i, int b, int c)
        {
            double h = _s[b].T - _s[c].T;
            if (Math.Abs(h) < 1e-5) return true;
            Vector3 v = (_s[b].P - _s[c].P) / (float)h;
            Vector3 at = _s[b].P + v * (float)(_s[i].T - _s[b].T);
            return Vector3.Distance(at, _s[i].P) < 0.04f + 0.3f * Vector3.Distance(_s[b].P, _s[c].P);
        }

        /// <summary>
        /// Velocity and turn at a moment, from a least-squares curve through the samples within
        /// <paramref name="half"/> seconds of it. False when too few good samples are near.
        /// </summary>
        public bool TryMotion(double at, float half, out Motion m)
        {
            m = default;
            int near = IndexAt(at);
            if (_s.Count < 3) return false;
            // At a low frame rate the same time holds too few samples: reach at least two each way.
            double gap = 0; int gaps = 0;
            for (int i = Math.Max(1, near - 2); i <= Math.Min(_s.Count - 1, near + 2); i++)
            {
                double g = _s[i].T - _s[i - 1].T;
                if (g < 0.06) { gap += g; gaps++; }
            }
            if (gaps > 0) half = Mathf.Max(half, (float)(gap / gaps) * 2.2f);
            double back = half, ahead = half;
            // A dropped frame leaves a hole: always reach two good samples each way, if there are any near.
            for (int i = near, k = 0; i >= 0 && k < 2; i--)
            {
                double u = at - _s[i].T;
                if (u > 0.075) break;
                if (u > 1e-4 && !Glitch(i) && ++k == 2) back = Math.Max(back, u);
            }
            for (int i = near, k = 0; i < _s.Count && k < 2; i++)
            {
                double u = _s[i].T - at;
                if (u > 0.075) break;
                if (u > 1e-4 && !Glitch(i) && ++k == 2) ahead = Math.Max(ahead, u);
            }

            // position = c0 + c1 x + c2 x² + c3 x³, x = (t - at) / half. The cubic follows how sharply a
            // fast swing speeds up and slows down; without it, the speed at the peak reads low.
            int first = -1, last = -1, n = 0, before = 0, after = 0;
            Array.Clear(s_Pow, 0, s_Pow.Length);
            for (int k = 0; k < 4; k++) s_Rhs[k] = Vector3.zero;
            Vector3 origin = Vector3.zero;
            for (int i = 0; i < _s.Count; i++)
            {
                double dt = _s[i].T - at;
                if (dt < -back - 1e-6 || dt > ahead + 1e-6 || Glitch(i)) continue;
                if (n == 0) origin = _s[i].P;
                double x = dt / half, w = 1.0 / (1.0 + x * x), q = w;
                Vector3 p = _s[i].P - origin;
                for (int k = 0; k < 7; k++) { s_Pow[k] += q; if (k < 4) s_Rhs[k] += p * (float)q; q *= x; }
                if (first < 0) first = i;
                last = i; n++;
                if (dt < -1e-4) before++; else if (dt > 1e-4) after++;
            }
            if (n < 3 || last == first) return false;
            int terms = n >= 5 && before >= 2 && after >= 2 ? 4 : n >= 3 ? 3 : 2;
            if (!Solve(terms) && !(terms > 2 && Solve(terms = 2))) return false;

            m.Velocity = s_Out[1] / half;
            float err = 0f;
            for (int i = first; i <= last; i++)
            {
                if (Glitch(i)) continue;
                float x = (float)((_s[i].T - at) / half);
                Vector3 fit = s_Out[0] + x * (s_Out[1] + x * (s_Out[2] + x * s_Out[3]));
                err += (_s[i].P - origin - fit).sqrMagnitude;
            }
            m.Error = Mathf.Sqrt(err / n);
            m.Used = n;
            Quaternion turn = _s[last].R * Quaternion.Inverse(_s[first].R);
            if (turn.w < 0f) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
            turn.ToAngleAxis(out float deg, out Vector3 axis);
            if (!float.IsNaN(axis.x) && !float.IsInfinity(axis.x) && deg > 0.01f)
                m.Turn = axis.normalized * (deg * Mathf.Deg2Rad / (float)(_s[last].T - _s[first].T));
            return true;
        }

        // Scratch space for the fit (main thread only), so no memory is allocated per frame.
        static readonly double[] s_Pow = new double[7];
        static readonly double[,] s_M = new double[4, 4];
        static readonly Vector3[] s_Rhs = new Vector3[4], s_R = new Vector3[4], s_Out = new Vector3[4];

        /// <summary>Solve the normal equations for the first <paramref name="n"/> terms (Gauss, with pivoting).</summary>
        static bool Solve(int n)
        {
            for (int r = 0; r < n; r++) { for (int c = 0; c < n; c++) s_M[r, c] = s_Pow[r + c]; s_R[r] = s_Rhs[r]; }
            for (int k = 0; k < n; k++)
            {
                int best = k;
                for (int r = k + 1; r < n; r++) if (Math.Abs(s_M[r, k]) > Math.Abs(s_M[best, k])) best = r;
                if (Math.Abs(s_M[best, k]) < 1e-7) return false;
                if (best != k)
                {
                    for (int c = 0; c < n; c++) (s_M[k, c], s_M[best, c]) = (s_M[best, c], s_M[k, c]);
                    (s_R[k], s_R[best]) = (s_R[best], s_R[k]);
                }
                for (int r = 0; r < n; r++)
                {
                    if (r == k) continue;
                    double f = s_M[r, k] / s_M[k, k];
                    for (int c = k; c < n; c++) s_M[r, c] -= f * s_M[k, c];
                    s_R[r] -= s_R[k] * (float)f;
                }
            }
            for (int k = 0; k < 4; k++) s_Out[k] = k < n ? s_R[k] / (float)s_M[k, k] : Vector3.zero;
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
