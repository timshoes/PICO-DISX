using System;
using System.Text;
using DiscGolf.Flight;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Automatic tests of the flight physics. Plain C#: runs inside Unity (menu, or batch
    /// DiscGolf.EditorTools.DiscGolfFlightTest.Run) and outside it.
    /// </summary>
    public static class FlightModelTests
    {
        const double Deg = Math.PI / 180;

        /// <summary>A throw along +z. Nose and hyzer in degrees; clockwise = right-hand backhand.</summary>
        public static FlightState Throw(DiscAero d, double speed, double rpm, double launch, double nose, double hyzer,
            bool clockwise = true, double wobble = 0, double height = 1.2)
        {
            double sg = clockwise ? 1 : -1, a = launch * Deg, p = (launch + nose) * Deg, r = hyzer * Deg * sg;
            // Hyzer: for a clockwise disc the left side is down, so its top leans left.
            var up = new V3d(-Math.Sin(r), Math.Cos(p) * Math.Cos(r), -Math.Sin(p) * Math.Cos(r));
            return FlightState.Launch(d, new V3d(0, height, 0), new V3d(0, Math.Sin(a) * speed, Math.Cos(a) * speed), up, sg * rpm * 2 * Math.PI / 60, wobble);
        }

        public struct Result { public double Distance, Right, Left, End, High, Time, Spin; public FlightState Last; }

        /// <summary>Fly to the ground. Right/Left: furthest to each side; End: side at landing (+ = right).</summary>
        public static Result Fly(FlightState s, DiscAero d, FlightAir air, double frame = 0.01, bool predict = false)
        {
            var r = new Result();
            FlightState prev = s;
            while (s.Position.y > 0 && r.Time < 20)
            {
                prev = s;
                if (predict) FlightModel.Predict(ref s, d, air, frame); else FlightModel.Advance(ref s, d, air, frame);
                r.Time += frame;
                r.Right = Math.Max(r.Right, s.Position.x); r.Left = Math.Min(r.Left, s.Position.x); r.High = Math.Max(r.High, s.Position.y);
            }
            double back = -s.Position.y / Math.Max(1e-9, prev.Position.y - s.Position.y);   // land on the ground, not past it
            V3d land = s.Position + (prev.Position - s.Position) * back;
            r.Distance = Math.Sqrt(land.x * land.x + land.z * land.z); r.End = land.x; r.Time -= back * frame; r.Last = s;
            r.Spin = Math.Abs(s.Spin(d)) * 60 / (2 * Math.PI);
            return r;
        }

        public static bool RunAll(StringBuilder log, DiscAero[] discs = null)
        {
            int failed = 0;
            void Check(string name, bool ok, string detail) { if (!ok) failed++; log.AppendLine($"  {(ok ? "PASS" : "FAIL")}  {name}: {detail}"); }
            var air = FlightAir.Standard;
            var all = discs ?? new[] { DiscAero.Putter(), DiscAero.Midrange(), DiscAero.FairwayDriver(), DiscAero.DistanceDriver() };
            DiscAero putter = all[0], mid = all[1], driver = all[3];

            // 1. No air: a thrown stone.
            {
                var none = air; none.Density = 0;
                var s = Throw(driver, 25, 1000, 20, 5, 15, true, 5);
                V3d p0 = s.Position, v0 = s.Velocity, h0 = s.AngularMomentum;
                FlightModel.Advance(ref s, driver, none, 1.7);
                V3d want = p0 + v0 * 1.7 + new V3d(0, -0.5 * 9.81 * 1.7 * 1.7, 0);
                Check("no air matches the projectile formula", (s.Position - want).Length < 1e-6, $"off by {(s.Position - want).Length:E1} m");
                Check("no air keeps the angular momentum", (s.AngularMomentum - h0).Length / h0.Length < 1e-9, $"off by {(s.AngularMomentum - h0).Length / h0.Length:E1}");
            }
            // 2. Frame rate.
            {
                var r20 = Fly(Throw(mid, 22, 900, 9, -2, 5, true, 6), mid, air, 0.02);
                double worst = 0;
                foreach (double hz in new[] { 72.0, 90, 120, 30 })
                {
                    var r = Fly(Throw(mid, 22, 900, 9, -2, 5, true, 6), mid, air, 1 / hz);
                    worst = Math.Max(worst, Math.Abs(r.Distance - r20.Distance) + Math.Abs(r.End - r20.End));
                }
                Check("same landing at 30, 50, 72, 90 and 120 frames a second", worst < 0.03, $"worst difference {worst * 100:0.0} cm");
            }
            // 3. Mirror.
            {
                double worst = 0;
                foreach (var d in all)
                    foreach (double hy in new[] { -20.0, 0, 20 })
                    {
                        var a = Fly(Throw(d, 23, 950, 10, 0, hy, true, 0), d, air); var b = Fly(Throw(d, 23, 950, 10, 0, hy, false, 0), d, air);
                        worst = Math.Max(worst, Math.Abs(a.End + b.End) + Math.Abs(a.Distance - b.Distance));
                    }
                Check("opposite spin is a mirror image", worst < 1e-6, $"worst difference {worst:E1} m");
            }
            // 4. The quick look-ahead used by aim lines agrees with the full flight.
            {
                double worst = 0;
                foreach (var d in all)
                    foreach (double v in new[] { 8.0, 16, 25 })
                    {
                        var a = Fly(Throw(d, v, v * 40, 9, -2, 10), d, air); var b = Fly(Throw(d, v, v * 40, 9, -2, 10), d, air, FlightModel.PredictStep, true);
                        worst = Math.Max(worst, Math.Abs(a.End - b.End) + Math.Abs(a.Distance - b.Distance));
                    }
                Check("aim-line prediction matches the flight", worst < 0.5, $"worst difference {worst:0.00} m");
            }
            // 5. Each disc does what its type does: right-hand backhand, flat, at its own speed.
            {
                double[] speed = { 18, 22, 24, 26 }, near = { 38, 57, 70, 88 }, far = { 52, 73, 87, 108 };
                string[] name = { "putter", "midrange", "fairway driver", "distance driver" };
                var end = new double[4];
                for (int i = 0; i < 4; i++)
                {
                    var r = Fly(Throw(all[i], speed[i], speed[i] * 40, 9, -2, 0), all[i], air);
                    end[i] = r.End - r.Right;
                    Check($"{name[i]} flies its distance and finishes left", r.Distance > near[i] && r.Distance < far[i] && r.End < 0 && (i == 0 ? r.Right < 1 : r.Right > 0),
                        $"{speed[i]:0} m/s: {r.Distance:0} m, {r.Right:0.0} m right then {-r.End:0.0} m left, {r.High:0.0} m high, {r.Time:0.0} s");
                }
                double hotPutter = Fly(Throw(putter, 26, 1040, 9, -2, 0), putter, air).Right, hotMid = Fly(Throw(mid, 26, 1040, 9, -2, 0), mid, air).Right;
                Check("thrown too hard, the putter (Turn 0) turns less than the midrange (Turn -1)", hotPutter < hotMid, $"{hotPutter:0.0} against {hotMid:0.0} m right at 26 m/s");
                Check("fade grows with the Fade number", -end[2] > -end[1] && -end[3] > -end[2], $"midrange {-end[1]:0.0}, fairway {-end[2]:0.0}, driver {-end[3]:0.0} m back to the left");
            }
            // 6. The headline target: 25 m/s and 1000 rpm with a distance driver, 90 to 110 m.
            {
                double best = 0, at = 0;
                for (double l = 4; l <= 16; l += 1) { var r = Fly(Throw(driver, 25, 1000, l, -3, 5), driver, air); if (r.Distance > best) { best = r.Distance; at = l; } }
                Check("driver at 25 m/s and 1000 rpm goes 90 to 110 m", best >= 90 && best <= 110, $"best {best:0} m, launched {at:0} degrees up, nose 3 down, 5 hyzer");
            }
            // 7. Behaviour that must come out of the physics.
            {
                var flat = Fly(Throw(driver, 24, 960, 9, -2, 0), driver, air); var nose = Fly(Throw(driver, 24, 960, 9, 8, 0), driver, air);
                Check("nose up stalls: higher, shorter", nose.High > flat.High + 1 && nose.Distance < flat.Distance - 10, $"{nose.High:0.0} m high and {nose.Distance:0} m, against {flat.High:0.0} and {flat.Distance:0}");
                var slow = Fly(Throw(mid, 16, 640, 9, -2, 0), mid, air); var fast = Fly(Throw(mid, 26, 1040, 9, -2, 0), mid, air);
                Check("thrown hard it turns right, thrown soft it fades left", fast.Right > 5 && slow.Right < 0.5 && slow.End < -1, $"26 m/s: {fast.Right:0.0} m right; 16 m/s: {-slow.End:0.0} m left");
                var flip = Fly(Throw(mid, 26, 1040, 8, -2, 12), mid, air);
                double roll = Lean(Throw(mid, 26, 1040, 8, -2, 12)); double most = roll; { var s = Throw(mid, 26, 1040, 8, -2, 12); for (int i = 0; i < 250 && s.Position.y > 0; i++) { FlightModel.Advance(ref s, mid, air, 0.01); most = Math.Max(most, Lean(s)); } }
                Check("hyzer flip: a tilted disc thrown hard stands up", most > -1, $"starts {-roll:0} degrees left side down, comes up to {(most < 0 ? $"{-most:0} left" : $"{most:0} right")}, {flip.Distance:0} m");
                var steep = Throw(mid, 20, 800, 12, 0, -65); var rl = Fly(steep, mid, air);
                Check("steep anhyzer comes down on its edge (a roller)", Math.Abs(rl.Last.Up.y) < 0.7, $"lands leaning {Math.Acos(Math.Abs(rl.Last.Up.y)) / Deg:0} degrees");
                var hz = Fly(Throw(mid, 20, 800, 9, -2, 20), mid, air); var an = Fly(Throw(mid, 20, 800, 9, -2, -20), mid, air);
                Check("hyzer curves left, anhyzer right", hz.End < -5 && an.Right > 5, $"{-hz.End:0.0} m left, {an.Right:0.0} m right");
            }
            // 8. Wobble drags and dies out; more spin holds the disc steadier.
            {
                var wob = Fly(Throw(mid, 22, 880, 9, -2, 0, true, 15), mid, air); var cl = Fly(Throw(mid, 22, 880, 9, -2, 0), mid, air); var s = Throw(mid, 22, 880, 9, -2, 0, true, 15); double w0 = s.WobbleDegrees; FlightModel.Advance(ref s, mid, air, 1);
                var clean = Throw(mid, 22, 880, 9, -2, 0); FlightModel.Advance(ref clean, mid, air, 1);
                Check("wobble dies out and costs speed", s.WobbleDegrees < w0 * 0.2 && s.Velocity.Length < clean.Velocity.Length, $"{w0:0} degrees to {s.WobbleDegrees:0.0} in a second; {s.Velocity.Length:0.0} against {clean.Velocity.Length:0.0} m/s, {cl.Distance - wob.Distance:0.0} m shorter");
                var lo = Throw(mid, 25, 600, 9, -2, 0); var hi = Throw(mid, 25, 1200, 9, -2, 0);
                FlightModel.Advance(ref lo, mid, air, 1); FlightModel.Advance(ref hi, mid, air, 1);
                Check("more spin resists turning", Lean(lo) > Lean(hi) * 1.5, $"after a second: {Lean(lo):0.0} degrees at 600 rpm, {Lean(hi):0.0} at 1200");
            }
            // 9. Wind.
            {
                var head = air; head.Wind = new V3d(0, 0, -5); var tail = air; tail.Wind = new V3d(0, 0, 5);
                var h = Fly(Throw(mid, 21, 840, 9, -2, 0), mid, head); var t = Fly(Throw(mid, 21, 840, 9, -2, 0), mid, tail);
                Check("a headwind makes it turn more", h.Right > t.Right + 2, $"{h.Right:0.0} m right into 5 m/s, {t.Right:0.0} with it behind");
            }
            // 10. Spin loss.
            {
                var r = Fly(Throw(driver, 25, 1000, 9, -2, 0), driver, air);
                Check("keeps most of its spin", r.Spin > 750 && r.Spin < 980, $"1000 rpm down to {r.Spin:0} at landing");
            }
            log.AppendLine(failed == 0 ? "  all flight tests passed" : $"  {failed} FAILED");
            return failed == 0;
        }

        /// <summary>Sideways lean, degrees, + = right side down.</summary>
        static double Lean(FlightState s) => Math.Asin(Math.Max(-1, Math.Min(1, s.Up.x))) / Deg;
    }
}
