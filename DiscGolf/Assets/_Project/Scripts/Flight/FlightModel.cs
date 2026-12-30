using System;

namespace DiscGolf.Flight
{
    /// <summary>
    /// A small double-precision vector, so the flight model is plain C# that runs (and is tested)
    /// without Unity. Same axes as Unity: x right, y up, z forward.
    /// </summary>
    public struct V3d
    {
        public double x, y, z;
        public V3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public static V3d operator +(V3d a, V3d b) => new V3d(a.x + b.x, a.y + b.y, a.z + b.z);
        public static V3d operator -(V3d a, V3d b) => new V3d(a.x - b.x, a.y - b.y, a.z - b.z);
        public static V3d operator *(V3d a, double s) => new V3d(a.x * s, a.y * s, a.z * s);
        public static double Dot(V3d a, V3d b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static V3d Cross(V3d a, V3d b) => new V3d(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public double Length => Math.Sqrt(x * x + y * y + z * z);
        public V3d Normalized { get { double l = Length; return l > 1e-12 ? this * (1.0 / l) : new V3d(0, 1, 0); } }
    }

    /// <summary>Everything about a disc in the air at one moment.</summary>
    public struct FlightState
    {
        public V3d Position;         // m
        public V3d Velocity;         // m/s, over the ground
        public V3d Up;               // the disc's axis, out of its top
        public V3d AngularMomentum;  // kg m2/s; + along Up is clockwise seen from above (Unity's sense)

        /// <summary>Spin about the disc's own axis, rad/s, + = clockwise seen from above.</summary>
        public double Spin(DiscAero d) => V3d.Dot(AngularMomentum, Up) / d.SpinInertia;

        /// <summary>How far the disc's axis is off its spin axis, degrees: the size of the wobble.</summary>
        public double WobbleDegrees
        {
            get
            {
                double l = AngularMomentum.Length;
                if (l < 1e-9) return 0;
                double c = Math.Abs(V3d.Dot(AngularMomentum, Up)) / l;
                return Math.Acos(Math.Min(1, c)) * 180.0 / Math.PI;
            }
        }

        /// <summary>
        /// A disc leaving the hand. <paramref name="spin"/> in rad/s, + = clockwise from above.
        /// <paramref name="wobbleDegrees"/> is how far the disc starts off its
        /// spin axis (0 = clean); <paramref name="up"/> is then the axis it wobbles around.
        /// </summary>
        public static FlightState Launch(DiscAero d, V3d position, V3d velocity, V3d up, double spin, double wobbleDegrees = 0)
        {
            up = up.Normalized;
            var s = new FlightState { Position = position, Velocity = velocity, Up = up, AngularMomentum = up * (d.SpinInertia * spin) };
            if (wobbleDegrees != 0)
            {
                V3d side = V3d.Cross(up, velocity).Normalized;
                double t = wobbleDegrees * Math.PI / 180.0;
                s.Up = (up * Math.Cos(t) + side * Math.Sin(t)).Normalized;
            }
            return s;
        }
    }

    /// <summary>The air and gravity a disc flies in.</summary>
    public struct FlightAir
    {
        public V3d Wind;         // m/s
        public double Density;   // kg/m3; 0 = no air
        public double Gravity;   // m/s2
        /// <summary>Sea level, 15 C (International Standard Atmosphere).</summary>
        public static FlightAir Standard => new FlightAir { Density = 1.225, Gravity = 9.81 };
    }

    /// <summary>
    /// The flight of a spinning disc: a rigid body under gravity, lift, drag and the turning moments
    /// of the air, stepped with fourth-order Runge-Kutta. Nothing here is told to turn or fade. The
    /// air pushes the nose down at high speed and up at low speed (the pitching moment); because the
    /// disc is a gyroscope, that push comes out a quarter turn later as a roll, and the rolled disc's
    /// lift then pulls it sideways. A right-hand backhand (clockwise from above) therefore turns right
    /// early and fades left late, and the opposite spin mirrors it.
    ///
    /// Equations: dp/dt = v;  m dv/dt = mg + L + D;  dH/dt = M;  dn/dt = w x n, with the turning rate
    /// w taken from the angular momentum H. Form of the forces and moments: Hummel 2003, "Frisbee
    /// Flight Simulation and Throw Biomechanics" (MS thesis, UC Davis), eq. 3.3 to 3.8. The numbers
    /// for each disc, and where each comes from, are in <see cref="DiscAero"/>.
    /// </summary>
    public static class FlightModel
    {
        /// <summary>Step of a real throw, seconds. The wobble of a fast-spinning disc turns ~35 times a second.</summary>
        public const double Step = 0.001;
        /// <summary>Step of the look-ahead for aim lines, seconds (no wobble there, so it can be long).</summary>
        public const double PredictStep = 0.02;

        struct Rate { public V3d P, V, N, H; }

        /// <summary>Advance by <paramref name="seconds"/> in steps no longer than <see cref="Step"/>.</summary>
        public static void Advance(ref FlightState s, DiscAero d, in FlightAir air, double seconds)
        {
            int n = Math.Max(1, (int)Math.Ceiling(seconds / Step - 1e-6));
            double h = seconds / n;
            for (int i = 0; i < n; i++) StepOnce(ref s, d, air, h, false);
        }

        /// <summary>One long step of a clean (not wobbling) disc, for predictions.</summary>
        public static void Predict(ref FlightState s, DiscAero d, in FlightAir air, double h) => StepOnce(ref s, d, air, h, true);

        static void StepOnce(ref FlightState s, DiscAero d, in FlightAir air, double h, bool clean)
        {
            Rate a = Derivative(s, d, air, clean);
            Rate b = Derivative(Add(s, a, h * 0.5), d, air, clean);
            Rate c = Derivative(Add(s, b, h * 0.5), d, air, clean);
            Rate e = Derivative(Add(s, c, h), d, air, clean);
            double k = h / 6.0;
            s.Position += (a.P + (b.P + c.P) * 2 + e.P) * k;
            s.Velocity += (a.V + (b.V + c.V) * 2 + e.V) * k;
            s.Up = (s.Up + (a.N + (b.N + c.N) * 2 + e.N) * k).Normalized;
            s.AngularMomentum += (a.H + (b.H + c.H) * 2 + e.H) * k;
            if (clean) s.AngularMomentum = s.Up * V3d.Dot(s.AngularMomentum, s.Up);
        }

        static FlightState Add(FlightState s, in Rate r, double h)
        {
            s.Position += r.P * h; s.Velocity += r.V * h; s.Up += r.N * h; s.AngularMomentum += r.H * h;
            return s;
        }

        static Rate Derivative(in FlightState s, DiscAero d, in FlightAir air, bool clean)
        {
            V3d n = s.Up.Normalized;
            double hSpin = V3d.Dot(s.AngularMomentum, n);
            Forces(s.Velocity - air.Wind, n, d, air.Density, out V3d force, out V3d moment, out double tiltDamp, out double spinDamp);
            Rate r;
            r.P = s.Velocity;
            r.V = force * (1.0 / d.Mass);
            r.V.y -= air.Gravity;
            double spinTorque = -spinDamp * hSpin / d.SpinInertia;
            if (clean && Math.Abs(hSpin) > d.SpinInertia * 10)
            {
                // A fast, clean gyroscope: the axis drifts at the rate that balances the moment
                // (steady precession, with the damping of that slow drift included).
                double q = 1.0 / (hSpin * hSpin + tiltDamp * tiltDamp);
                r.N = moment * (hSpin * q) - V3d.Cross(n, moment) * (tiltDamp * q);
                r.H = r.N * hSpin + n * spinTorque;
            }
            else
            {
                V3d w = (s.AngularMomentum - n * hSpin) * (1.0 / d.TiltInertia);
                r.N = V3d.Cross(w, n);
                r.H = moment - w * tiltDamp + n * spinTorque;
            }
            return r;
        }

        /// <summary>
        /// Force (N) and turning moment (N m) of the air on the disc, and the resistance to tilting
        /// and to spinning (N m per rad/s). <paramref name="air"/> is the disc's velocity through the air.
        /// </summary>
        public static void Forces(V3d air, V3d n, DiscAero d, double density, out V3d force, out V3d moment, out double tiltDamp, out double spinDamp)
        {
            force = moment = default; tiltDamp = spinDamp = 0;
            double speed = air.Length;
            if (speed < 1e-3 || density <= 0) return;
            V3d dir = air * (1.0 / speed);
            double sin = Math.Max(-1, Math.Min(1, -V3d.Dot(dir, n)));
            double alpha = Math.Asin(sin);    // angle of attack, + = nose above the path
            double area = Math.PI * 0.25 * d.Diameter * d.Diameter;
            double q = 0.5 * density * speed * speed * area;
            d.Coefficients(alpha, out double cl, out double cd, out double cm);

            force = dir * (-q * cd);
            V3d lift = n + dir * sin;         // the part of the axis square to the path
            double ll = lift.Length;
            if (ll > 1e-6)
            {
                force += lift * (q * cl / ll);
                // Nose up is a turn about the disc's left side.
                moment = V3d.Cross(n, dir) * (-q * d.Diameter * cm / ll);
            }
            double perRate = 0.25 * density * speed * area * d.Diameter * d.Diameter;
            tiltDamp = perRate * d.TiltDamping;
            spinDamp = perRate * d.SpinDamping;
        }
    }
}
