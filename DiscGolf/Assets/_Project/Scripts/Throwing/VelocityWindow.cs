using System.Collections.Generic;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Ring buffer of hand (or controller) positions over the last fraction of a second, and the
    /// release-velocity estimate built from it. Hand tracking samples slower than a fast arm moves
    /// and can drop frames, so the estimate looks at a window (default 100 ms) instead of the last
    /// two samples, clamps impossible spikes and weights toward the fastest part of the swing.
    /// </summary>
    public class VelocityWindow
    {
        struct Sample
        {
            public double Time;
            public Vector3 Position;
        }

        readonly List<Sample> _samples = new List<Sample>(128);
        readonly float _keepSeconds;

        public VelocityWindow(float keepSeconds = 0.6f) { _keepSeconds = keepSeconds; }

        public int Count => _samples.Count;

        public void Clear() => _samples.Clear();

        public void Add(double time, Vector3 position)
        {
            if (_samples.Count > 0 && time <= _samples[_samples.Count - 1].Time) return;
            _samples.Add(new Sample { Time = time, Position = position });
            while (_samples.Count > 2 && time - _samples[0].Time > _keepSeconds) _samples.RemoveAt(0);
        }

        /// <summary>Straight-line distance the hand travelled over the last <paramref name="seconds"/>.</summary>
        public float PathLength(double now, float seconds)
        {
            float length = 0f;
            for (int i = 1; i < _samples.Count; i++)
            {
                if (now - _samples[i - 1].Time > seconds) continue;
                length += Vector3.Distance(_samples[i - 1].Position, _samples[i].Position);
            }
            return length;
        }

        /// <summary>Fastest step speed in the last <paramref name="seconds"/>, and when it happened.</summary>
        public float PeakSpeed(double now, float seconds, float maxSpeed, out double peakTime)
        {
            float peak = 0f;
            peakTime = now;
            for (int i = 1; i < _samples.Count; i++)
            {
                var a = _samples[i - 1];
                var b = _samples[i];
                if (now - b.Time > seconds) continue;
                double dt = b.Time - a.Time;
                if (dt < 1e-4 || dt > 0.25) continue;
                float s = Mathf.Min(Vector3.Distance(a.Position, b.Position) / (float)dt, maxSpeed);
                if (s > peak) { peak = s; peakTime = b.Time; }
            }
            return peak;
        }

        /// <summary>
        /// Estimate the release velocity from the samples in the last <paramref name="window"/> seconds.
        /// Each step velocity is clamped to <paramref name="maxSpeed"/> (wobble filter), then averaged
        /// with weights that grow with speed and recency so the peak of the swing dominates.
        /// Returns false if there is not enough data (tracking lost for the whole window).
        /// </summary>
        public bool TryEstimate(double now, float window, float maxSpeed, out Vector3 velocity, out float peakSpeed)
        {
            velocity = Vector3.zero;
            peakSpeed = 0f;
            Vector3 sum = Vector3.zero;
            float weightSum = 0f;
            int used = 0;

            for (int i = 1; i < _samples.Count; i++)
            {
                var a = _samples[i - 1];
                var b = _samples[i];
                if (now - b.Time > window || b.Time > now + 1e-6) continue;

                double dt = b.Time - a.Time;
                if (dt < 1e-4 || dt > 0.25) continue; // duplicate frame, or a gap too long to bridge

                Vector3 v = (b.Position - a.Position) / (float)dt;
                float speed = v.magnitude;
                if (speed > maxSpeed) v = v / speed * maxSpeed;
                speed = Mathf.Min(speed, maxSpeed);

                float recency = 1f - Mathf.Clamp01((float)(now - b.Time) / Mathf.Max(window, 1e-3f)) * 0.5f;
                float w = (0.25f + speed * speed) * recency * (float)dt;
                sum += v * w;
                weightSum += w;
                peakSpeed = Mathf.Max(peakSpeed, speed);
                used++;
            }

            if (used == 0 || weightSum <= 0f) return false;
            velocity = sum / weightSum;
            return true;
        }

        // Step velocity i (from sample i-1 to i), clamped.
        bool Step(int i, float maxSpeed, out Vector3 v)
        {
            v = Vector3.zero;
            if (i < 1 || i >= _samples.Count) return false;
            double dt = _samples[i].Time - _samples[i - 1].Time;
            if (dt < 1e-4 || dt > 0.25) return false;
            v = (_samples[i].Position - _samples[i - 1].Position) / (float)dt;
            if (v.magnitude > maxSpeed) v = v.normalized * maxSpeed;
            return true;
        }

        // Step velocity i, median-filtered with its neighbours component by component: a one-frame
        // tracking glitch (a jump out and back) cancels instead of reading as a fast swing.
        bool Smoothed(int i, float maxSpeed, out Vector3 v)
        {
            v = Vector3.zero;
            if (!Step(i, maxSpeed, out var b)) return false;
            bool ha = Step(i - 1, maxSpeed, out var a), hc = Step(i + 1, maxSpeed, out var c);
            if (!ha && !hc) { v = b; return true; }
            // The newest step has no follower yet: trust it if it agrees with the one before.
            if (!hc) { v = Vector3.Dot(a, b) > 0f ? b : a; return true; }
            if (!ha) a = c;
            v = new Vector3(Med(a.x, b.x, c.x), Med(a.y, b.y, c.y), Med(a.z, b.z, c.z));
            return true;
        }

        static float Med(float a, float b, float c) => Mathf.Max(Mathf.Min(a, b), Mathf.Min(Mathf.Max(a, b), c));

        /// <summary>Fastest glitch-filtered speed in the last <paramref name="seconds"/>, and when it happened.</summary>
        public float SmoothedPeak(double now, float seconds, float maxSpeed, out double peakTime)
        {
            float peak = 0f; peakTime = now;
            for (int i = 1; i < _samples.Count; i++)
            {
                if (_samples[i].Time > now + 1e-6 || now - _samples[i].Time > seconds) continue;
                if (!Smoothed(i, maxSpeed, out var v)) continue;
                float s = v.magnitude;
                if (s > peak) { peak = s; peakTime = _samples[i].Time; }
            }
            return peak;
        }

        /// <summary>Mean glitch-filtered velocity of the steps within <paramref name="half"/> seconds of <paramref name="at"/>.</summary>
        public bool SmoothedVelocity(double at, float half, float maxSpeed, out Vector3 velocity)
        {
            velocity = Vector3.zero; int n = 0;
            for (int i = 1; i < _samples.Count; i++)
            {
                if (System.Math.Abs(_samples[i].Time - at) > half) continue;
                if (!Smoothed(i, maxSpeed, out var v)) continue;
                velocity += v; n++;
            }
            if (n == 0) return false;
            velocity /= n;
            return true;
        }
    }
}
