using System;
using System.Collections.Generic;
using System.Text;
using DiscGolf.Throwing;
using UnityEditor;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Feeds simulated swings to the <see cref="ReleaseJudge"/> and checks when the disc leaves the
    /// hand: strong swings let go by themselves at the apex, putts and tosses on the grip, reach-
    /// backs, practice waggles and tracking jitter never throw. Each swing runs as a hand (72 Hz,
    /// jitter, glitches) and as a controller (90 Hz, clean).
    /// Batch: -executeMethod DiscGolf.EditorTools.DiscGolfSwingTest.SwingSweep
    /// What this proves: the timing and speed rules on known swings. What it cannot: how a real
    /// arm feels, or the tracking quirks of a particular headset.
    /// </summary>
    public static class DiscGolfSwingTest
    {
        struct Swing
        {
            public string Name;
            public float Peak;            // peak hand speed, m/s (0 = no forward pull)
            public Func<double, double, float> Grip;  // (t, peakTime) -> grip 0..1
            public ReleaseJudge.Kind Expect;
            public float MinSpeedFraction;  // release speed at least this fraction of the peak
            public double LatestAfterPeak;  // release no later than this after the peak (s)
            public double DropAfterPeak;    // tracking lost from this long after the peak (<0 = never)
            public float ReachBackSpeed;    // m/s
            public bool Waggle;
        }

        [MenuItem("DiscGolf/Self Test/Swing Sweep")]
        public static void SwingSweep()
        {
            var swings = new List<Swing>
            {
                new Swing { Name = "strong drive, grip held", Peak = 12f, Grip = (t, p) => 1f, Expect = ReleaseJudge.Kind.Apex, MinSpeedFraction = 0.85f, LatestAfterPeak = 0.05, DropAfterPeak = -1, ReachBackSpeed = 4f },
                new Swing { Name = "medium drive, grip held", Peak = 7.5f, Grip = (t, p) => 1f, Expect = ReleaseJudge.Kind.Apex, MinSpeedFraction = 0.8f, LatestAfterPeak = 0.09, DropAfterPeak = -1, ReachBackSpeed = 3f },
                new Swing { Name = "drive, let go late", Peak = 9f, Grip = (t, p) => t > p + 0.15 ? 0f : 1f, Expect = ReleaseJudge.Kind.Apex, MinSpeedFraction = 0.85f, LatestAfterPeak = 0.07, DropAfterPeak = -1, ReachBackSpeed = 3f },
                new Swing { Name = "drive, fingers ease early", Peak = 9f, Grip = (t, p) => t > p - 0.03 ? 0.7f : 1f, Expect = ReleaseJudge.Kind.Opening, MinSpeedFraction = 0.75f, LatestAfterPeak = 0.0, DropAfterPeak = -1, ReachBackSpeed = 3f },
                new Swing { Name = "putt, open after the push", Peak = 3f, Grip = (t, p) => t > p + 0.08 ? 0f : 1f, Expect = ReleaseJudge.Kind.Opened, MinSpeedFraction = 0.85f, LatestAfterPeak = 0.12, DropAfterPeak = -1, ReachBackSpeed = 1f },
                new Swing { Name = "approach toss, open late", Peak = 4.5f, Grip = (t, p) => t > p + 0.18 ? 0f : 1f, Expect = ReleaseJudge.Kind.Opened, MinSpeedFraction = 0.8f, LatestAfterPeak = 0.22, DropAfterPeak = -1, ReachBackSpeed = 1.5f },
                new Swing { Name = "drive, tracking drops at the peak", Peak = 10f, Grip = (t, p) => 1f, Expect = ReleaseJudge.Kind.None, MinSpeedFraction = 0.85f, LatestAfterPeak = 0.06, DropAfterPeak = 0.005, ReachBackSpeed = 3f },
                new Swing { Name = "fast reach-back, then hold", Peak = 0f, Grip = (t, p) => 1f, Expect = ReleaseJudge.Kind.None, DropAfterPeak = -1, ReachBackSpeed = 8f },
                new Swing { Name = "practice waggle, held", Peak = 0f, Grip = (t, p) => 1f, Expect = ReleaseJudge.Kind.None, DropAfterPeak = -1, ReachBackSpeed = 1f, Waggle = true },
                new Swing { Name = "standing still, jittery", Peak = 0f, Grip = (t, p) => 1f, Expect = ReleaseJudge.Kind.None, DropAfterPeak = -1, ReachBackSpeed = 0f },
            };

            int pass = 0, total = 0;
            var sb = new StringBuilder("[DISX] Swing sweep\n");
            foreach (var s in swings)
                foreach (bool hand in new[] { true, false })
                {
                    total++;
                    bool ok = Run(s, hand, out string line);
                    if (ok) pass++;
                    sb.Append($"  {(ok ? "PASS" : "FAIL")} {(hand ? "hand" : "controller")}: {s.Name}: {line}\n");
                }
            sb.Append($"  {pass} of {total} passed");
            Debug.Log(sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(pass == total ? 0 : 3);
        }

        static bool Run(Swing s, bool hand, out string line)
        {
            var judge = new ReleaseJudge();
            var rnd = new System.Random(hand ? 7 : 11);
            float hz = hand ? 72f : 90f, dt = 1f / hz;
            float jitter = hand ? 0.003f : 0.0005f;
            Vector3 fwd = Vector3.forward;
            Vector3 discUp = Quaternion.Euler(0f, 0f, 15f) * Vector3.up;  // 15 degrees of tilt

            // Timeline: settle 0.4 s, reach back, pause 0.1 s, pull through (speed sin^2), follow-through, rest.
            Vector3 start = new Vector3(0.1f, 1.1f, 0f);
            Vector3 back = new Vector3(-0.3f, 1.1f, -0.5f);
            float reach = s.ReachBackSpeed > 0f ? Vector3.Distance(start, back) / s.ReachBackSpeed * 1.6f : 0f;
            double pullStart = 0.4 + reach + 0.1;
            float pullLen = 1.1f;
            float pullT = s.Peak > 0f ? 2f * pullLen / s.Peak : 0f;
            double peakTime = pullStart + pullT * 0.5;
            double end = pullStart + pullT + 1.0;
            if (s.Peak <= 0f) end = pullStart + 2.0;

            judge.Begin(0.0);
            ReleaseJudge.Decision d = default;
            double t = 0.0;
            int frame = 0;
            for (; t < end; t += dt, frame++)
            {
                Vector3 p = HandAt(t, s, start, back, reach, pullStart, pullT, pullLen);
                p += new Vector3(Noise(rnd), Noise(rnd), Noise(rnd)) * jitter;
                if (hand && frame % 97 == 50) p += new Vector3(0.06f, 0f, 0.06f);  // a tracking glitch now and then
                bool tracked = s.DropAfterPeak < 0 || t < peakTime + s.DropAfterPeak;
                float grip = s.Grip(t, peakTime);
                if (tracked) judge.Add(t, p, discUp, fwd);
                d = judge.Step(t, tracked, grip, grip <= 0.5f, fwd, p);
                if (d.Kind != ReleaseJudge.Kind.None) break;
            }

            var expect = s.Expect;
            if (s.DropAfterPeak >= 0) expect = d.Kind == ReleaseJudge.Kind.Apex ? ReleaseJudge.Kind.Apex : ReleaseJudge.Kind.Lost;
            if (d.Kind == ReleaseJudge.Kind.None)
            {
                line = expect == ReleaseJudge.Kind.None ? "held, no throw" : $"never released (expected {expect})";
                return expect == ReleaseJudge.Kind.None;
            }
            float speed = d.Velocity.magnitude;
            double rel = d.Time - peakTime;
            float angle = Vector3.Angle(new Vector3(d.Velocity.x, 0f, d.Velocity.z), fwd);
            float tilt = Vector3.Angle(d.DiscUp, discUp);
            line = $"{d.Kind} {rel * 1000:+0;-0} ms from the peak, {speed:0.0} of {s.Peak:0.0} m/s, {angle:0} deg off line, tilt kept within {tilt:0} deg";
            if (expect == ReleaseJudge.Kind.None) { line = "threw by mistake: " + line; return false; }
            bool kindOk = d.Kind == expect;
            bool speedOk = speed >= s.MinSpeedFraction * s.Peak;
            bool timeOk = rel <= s.LatestAfterPeak + 1e-3 && rel >= -0.2;
            if (!kindOk) line += $" (expected {expect})";
            if (!speedOk) line += " (too slow)";
            if (!timeOk) line += " (late)";
            return kindOk && speedOk && timeOk && tilt < 1f;
        }

        static Vector3 HandAt(double t, Swing s, Vector3 start, Vector3 back, float reach, double pullStart, float pullT, float pullLen)
        {
            if (t < 0.4) return start;
            if (t < 0.4 + reach)
            {
                float u = (float)((t - 0.4) / reach);
                return Vector3.Lerp(start, back, u * u * (3f - 2f * u));
            }
            if (s.Waggle)
            {
                // Small forward-and-back rehearsal swings around the reach-back, never letting go.
                float w = Mathf.Sin((float)(t - pullStart) * Mathf.PI * 2f * 1.2f);
                return back + new Vector3(0.1f * w, 0f, 0.18f * w);
            }
            if (s.Peak <= 0f || t < pullStart) return back;
            // Pull through: speed v(u) = peak * sin^2(pi u), the path curving from the line to across the body.
            float uu = Mathf.Clamp01((float)((t - pullStart) / pullT));
            float dist = pullLen * (uu - Mathf.Sin(2f * Mathf.PI * uu) / (2f * Mathf.PI));
            // Integrate a gently curving path by sampling the heading along the distance.
            Vector3 p = back;
            const int steps = 200;
            float ds = pullLen / steps, done = 0f;
            for (int i = 0; i < steps && done < dist; i++)
            {
                float step = Mathf.Min(ds, dist - done);
                float a = Mathf.Lerp(-20f, 70f, (done + step * 0.5f) / pullLen) * Mathf.Deg2Rad;
                p += new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * step;
                done += step;
            }
            return p;
        }

        static float Noise(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
    }
}
