using System;
using System.Text;
using DiscGolf.Throwing;
using UnityEditor;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Feeds simulated swings, whose true speed and direction are known at every moment, to the
    /// <see cref="ReleaseJudge"/>, and checks that the disc leaves when it should, along the hand's
    /// path and at the hand's speed. Each swing runs as a controller (72 and 36 samples a second, half
    /// a millimetre of noise) and as a bare hand (72 a second, 2 mm of noise, a jump now and then).
    /// Batch: -executeMethod DiscGolf.EditorTools.DiscGolfSwingTest.SwingSweep
    /// What this proves: the timing, speed and direction rules on known swings. What it cannot: how a
    /// real arm feels, or the tracking quirks of a particular headset.
    /// </summary>
    public static class DiscGolfSwingTest
    {
        class Swing
        {
            public string Name;
            public float Peak;                  // peak hand speed, m/s (0 = no forward pull)
            public double OpenAt = 99;          // seconds after the peak that the fingers start to open
            public double OpenTakes = 0.05;     // seconds for the grip to go from closed to open
            public float GripWobble;            // how far the grip eases during the swing without letting go
            public double Settle = 0;           // open this long after everything has stopped instead
            public double HideFrom = 99, HideFor = 0; // out of sight, seconds after the peak
            public float JumpAtOpen;            // tracking jumps by this much around the release, m
            public bool SelfRelease;
            public ReleaseJudge.Kind Expect = ReleaseJudge.Kind.LetGo;
            public bool ExpectProblem;
            public float MinShare = 0.93f, MaxShare = 1.05f;   // measured speed against the true peak speed
            public bool HandsOnly, ControllerOnly;
            public bool FullRateOnly;           // too short to measure at 36 samples a second
        }

        [MenuItem("DiscGolf/Self Test/Swing Sweep")]
        public static void SwingSweep()
        {
            var K = ReleaseJudge.Kind.None;
            var swings = new[]
            {
                new Swing { Name = "drive, let go at the fastest point", Peak = 12f, OpenAt = 0 },
                new Swing { Name = "drive, 60 ms late", Peak = 12f, OpenAt = 0.06 },
                new Swing { Name = "drive, 100 ms late", Peak = 9f, OpenAt = 0.10 },
                new Swing { Name = "drive, 40 ms early", Peak = 10f, OpenAt = -0.04, MinShare = 0.85f },
                new Swing { Name = "drive, slow fingers", Peak = 10f, OpenAt = -0.02, OpenTakes = 0.12 },
                new Swing { Name = "very fast drive", Peak = 17f, OpenAt = 0.03, MinShare = 0.88f, FullRateOnly = true },
                new Swing { Name = "approach", Peak = 6f, OpenAt = 0.05 },
                new Swing { Name = "putt", Peak = 3f, OpenAt = 0.04, MaxShare = 1.12f },
                new Swing { Name = "drive, grip eases to 0.7 but holds on", Peak = 10f, GripWobble = 0.3f, Expect = K },
                new Swing { Name = "drive, never let go", Peak = 12f, Expect = K },
                new Swing { Name = "let go after stopping", Peak = 8f, Settle = 0.5, MinShare = 0f, MaxShare = 0.1f },
                new Swing { Name = "held at the chest, out of sight", Peak = 0f, HideFrom = -0.5, HideFor = 0.6, Expect = K },
                new Swing { Name = "seen again just before the release", Peak = 10f, OpenAt = 0.04, HideFrom = -0.25, HideFor = 0.12 },
                new Swing { Name = "out of sight 40 ms before letting go", Peak = 10f, OpenAt = 0.04, HideFrom = 0.03, HideFor = 9, ControllerOnly = true },
                new Swing { Name = "out of sight long before letting go", Peak = 10f, OpenAt = 0.15, HideFrom = -0.15, HideFor = 9, ExpectProblem = true, ControllerOnly = true },
                new Swing { Name = "one-sample jump at the release", Peak = 9f, OpenAt = 0.02, JumpAtOpen = 0.5f, MinShare = 0.88f },
                new Swing { Name = "bare hand vanishes at the fastest point", Peak = 10f, HideFrom = 0.02, HideFor = 9, Expect = ReleaseJudge.Kind.Lost, HandsOnly = true, MinShare = 0.85f, MaxShare = 1.08f },
                new Swing { Name = "option: self-release", Peak = 11f, SelfRelease = true, Expect = ReleaseJudge.Kind.Self },
            };

            int pass = 0, total = 0;
            var sb = new StringBuilder("[DISX] Swing sweep\n");
            foreach (var s in swings)
                foreach (var (hand, hz) in new[] { (false, 72f), (false, 36f), (true, 72f) })
                {
                    if ((hand && s.ControllerOnly) || (!hand && s.HandsOnly) || (hz < 50f && s.FullRateOnly)) continue;
                    // Many small shifts of the sampling, so nothing depends on where a sample falls.
                    bool ok = true; string worst = "";
                    for (int k = 0; k < 12; k++)
                        if (!Run(s, hand, hz, k, out string line)) { ok = false; worst = line; break; }
                        else if (k == 0) worst = line;
                    total++;
                    if (ok) pass++;
                    sb.Append($"  {(ok ? "PASS" : "FAIL")} {(hand ? "hand" : "controller")} {hz:0} Hz: {s.Name}: {worst}\n");
                }

            foreach (var (name, ok) in MathChecks())
            {
                total++; if (ok) pass++;
                sb.Append($"  {(ok ? "PASS" : "FAIL")} {name}\n");
            }
            sb.Append($"  {pass} of {total} passed");
            Debug.Log(sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(pass == total ? 0 : 3);
        }

        static (string, bool)[] MathChecks()
        {
            float typical = ThrowMath.SpinFromSwing(20f, 3f);
            return new[]
            {
                ($"spin of an ordinary 20 m/s throw is {typical * 60f:0} rpm (measured players: 740 to 800)", typical * 60f > 720f && typical * 60f < 840f),
                ("more wrist gives more spin, less wrist less", ThrowMath.SpinFromSwing(12f, 4f) > ThrowMath.SpinFromSwing(12f, 1f)),
                ("a wild twist cannot invent spin", ThrowMath.SpinFromSwing(10f, 50f) <= 9.51f && ThrowMath.SpinFromSwing(10f, -50f) >= 3.49f),
                ("a clean turn has no wobble", ThrowMath.WobbleFrom(Vector3.up * 15f, Vector3.up, 8f) == 0f),
                ("a tumbling hand gives wobble", ThrowMath.WobbleFrom(Vector3.right * 25f, Vector3.up, 6f) > 3f),
                ("backhand and forehand spin opposite ways, mirrored for the left hand",
                    ThrowMath.SpinSign(ThrowType.Backhand, true) > 0 && ThrowMath.SpinSign(ThrowType.Forehand, true) < 0 &&
                    ThrowMath.SpinSign(ThrowType.Backhand, false) < 0 && ThrowMath.SpinSign(ThrowType.Forehand, false) > 0),
            };
        }

        const float PullLength = 1.2f;
        const double PullStart = 1.3;

        static bool Run(Swing s, bool hand, float hz, int shift, out string line)
        {
            var judge = new ReleaseJudge { SelfRelease = s.SelfRelease, LostSpeed = hand ? 5f : 0f };
            var rnd = new System.Random(100 + shift);
            double dt = 1.0 / hz;
            float noise = hand ? 0.002f : 0.0005f;
            double pull = s.Peak > 0f ? 2.0 * PullLength / s.Peak : 0.4, peak = PullStart + pull * 0.5;
            double open = s.Settle > 0 ? PullStart + pull + s.Settle : peak + s.OpenAt;
            Vector3 fwd = Vector3.forward, tilt = Quaternion.Euler(0f, 0f, 15f) * Vector3.up;

            judge.Begin(0.0);
            bool latched = true, jumped = false;
            ReleaseJudge.Decision d = default;
            for (double t = dt * shift / 12.0; t < PullStart + pull + 1.2; t += dt)
            {
                Vector3 p = At(s, t, pull);
                p += new Vector3(N(rnd), N(rnd), N(rnd)) * noise;
                if (hand && (int)(t * hz) % 97 == 50) p += new Vector3(0.08f, 0f, 0.05f);
                if (s.JumpAtOpen > 0f && !jumped && t >= open) { p += Vector3.up * s.JumpAtOpen; jumped = true; }
                float grip = 1f;
                if (t > open) grip = Mathf.Clamp01(1f - (float)((t - open) / s.OpenTakes));
                else if (s.GripWobble > 0f && Math.Abs(t - peak) < 0.08) grip = 1f - s.GripWobble;
                if (latched && grip <= 0.45f) latched = false;
                bool seen = t < peak + s.HideFrom || t > peak + s.HideFrom + s.HideFor;
                if (seen)
                    judge.Add(new HandTrack.Sample { T = t, P = p, R = Quaternion.Euler(0f, (float)(t * 400.0), 0f), DiscUp = tilt, Grip = grip }, fwd);
                d = judge.Step(t, seen, !latched && (seen || !hand), fwd);
                if (d.Kind != ReleaseJudge.Kind.None) break;
            }

            if (s.Expect == ReleaseJudge.Kind.None || d.Kind == ReleaseJudge.Kind.None)
            {
                line = d.Kind == ReleaseJudge.Kind.None ? "held on" : $"threw by mistake ({d.Kind})";
                return d.Kind == s.Expect;
            }
            if (s.ExpectProblem) { line = d.Ok ? $"accepted {d.Velocity.magnitude:0.0} m/s from bad data" : "refused, disc kept"; return !d.Ok; }
            Vector3 real = (At(s, d.Time + 0.0005, pull) - At(s, d.Time - 0.0005, pull)) / 0.001f;
            float speed = d.Velocity.magnitude, off = real.magnitude > 0.5f ? Vector3.Angle(d.Velocity, real) : 0f;
            line = $"{d.Kind}, {(d.Time - peak) * 1000.0:+0;-0} ms from the fastest point, {speed:0.0} of {s.Peak:0.0} m/s, {off:0.0}° from the hand's path{(d.Ok ? "" : ", problem: " + d.Problem)}";
            // Half the samples (dropped frames): a wider band, still close enough to feel right.
            bool half = hz < 50f;
            float min = half ? Mathf.Min(s.MinShare, s.OpenAt < 0 ? 0.75f : 0.85f) : s.MinShare, max = half ? Mathf.Max(s.MaxShare, 1.12f) : s.MaxShare;
            return d.Ok && d.Kind == s.Expect && speed >= min * s.Peak && speed <= max * s.Peak && off < (hand || half ? 8f : 5f) && Vector3.Angle(d.DiscUp, tilt) < 0.1f;
        }

        /// <summary>Where the hand is: a reach-back, a pause, then a pull along a gentle curve with speed peak x sin².</summary>
        static Vector3 At(Swing s, double t, double pull)
        {
            Vector3 start = new Vector3(0.1f, 1.1f, 0f), back = new Vector3(-0.3f, 1.1f, -0.5f);
            if (t < 0.4) return start;
            if (t < 1.1) { float u = (float)((t - 0.4) / 0.7); return Vector3.Lerp(start, back, u * u * (3f - 2f * u)); }
            if (s.Peak <= 0f || t < PullStart) return back;
            double x = Math.Min(1.0, (t - PullStart) / pull);
            double along = PullLength * (x - Math.Sin(2.0 * Math.PI * x) / (2.0 * Math.PI));
            // Heading turns steadily from 25 degrees left to 45 right over the pull: an arc.
            double a0 = -25.0 * Math.PI / 180.0, k = 70.0 * Math.PI / 180.0 / PullLength, a = a0 + k * along;
            return back + new Vector3((float)((Math.Cos(a0) - Math.Cos(a)) / k), (float)(along * 0.1), (float)((Math.Sin(a) - Math.Sin(a0)) / k));
        }

        static float N(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
    }
}
