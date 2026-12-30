using System.Collections.Generic;
using DiscGolf.Throwing;
using UnityEngine;

namespace DiscGolf.Flight
{
    /// <summary>
    /// Flies a throw ahead of time with the same physics as <see cref="DiscFlight"/> (no
    /// collisions), so the aim line can show the real climb of the disc up to its highest point.
    /// </summary>
    public static class FlightPredict
    {
        public const float Step = (float)FlightModel.PredictStep;

        public static V3d D(Vector3 v) => new V3d(v.x, v.y, v.z);
        public static Vector3 V(V3d v) => new Vector3((float)v.x, (float)v.y, (float)v.z);

        /// <summary>The air right now, from the game's wind and gravity.</summary>
        public static FlightAir Air
        {
            get
            {
                var a = FlightAir.Standard;
                a.Wind = D(DiscFlight.Wind);
                a.Gravity = -DiscFlight.Gravity.y;
                return a;
            }
        }

        /// <summary>The disc as it leaves the hand.</summary>
        public static FlightState Launch(DiscAero aero, ThrowRelease r)
        {
            float spinSign = Mathf.Sign(r.SpinRps == 0 ? 1 : r.SpinRps);
            Vector3 up = ThrowMath.OrientationFor(r.Velocity, r.HyzerDegrees, r.NoseDegrees, spinSign) * Vector3.up;
            return FlightState.Launch(aero, D(r.Position), D(r.Velocity), D(up), r.SpinRps * 2.0 * System.Math.PI, r.WobbleDegrees);
        }

        /// <summary>
        /// Points of the flight from the release, every <see cref="Step"/> s, up to the top of the
        /// climb (or <paramref name="maxSeconds"/>). Returns the highest point.
        /// </summary>
        public static Vector3 ToApex(DiscSpec spec, ThrowRelease r, List<Vector3> points, float maxSeconds = 4f, bool toApex = true, float drop = 30f)
        {
            points?.Clear();
            r.WobbleDegrees = 0f;
            var aero = DiscModel.For(spec);
            var air = Air;
            var s = Launch(aero, r);
            Vector3 apex = r.Position;
            points?.Add(apex);
            for (float t = 0f; t < maxSeconds; t += Step)
            {
                FlightModel.Predict(ref s, aero, air, FlightModel.PredictStep);
                Vector3 p = V(s.Position);
                points?.Add(p);
                if (p.y > apex.y) apex = p;
                if (toApex && s.Velocity.y <= 0) break;
                if (p.y < r.Position.y - drop) break;
            }
            return apex;
        }
    }
}
