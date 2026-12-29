using System.Collections.Generic;
using DiscGolf.Throwing;
using UnityEngine;

namespace DiscGolf.Flight
{
    /// <summary>
    /// Flies a throw ahead of time with the same flight model as <see cref="DiscFlight"/> (no
    /// collisions), so the aim line can show the real climb of the disc up to its highest point.
    /// </summary>
    public static class FlightPredict
    {
        public const float Step = 0.02f;

        /// <summary>
        /// Points of the flight from the release, every <see cref="Step"/> s, up to the top of the
        /// climb (or <paramref name="maxSeconds"/>). Returns the highest point.
        /// </summary>
        public static Vector3 ToApex(DiscSpec spec, ThrowRelease r, List<Vector3> points, float maxSeconds = 4f, bool toApex = true)
        {
            points?.Clear();
            float spinSign = Mathf.Sign(r.SpinRps == 0 ? 1 : r.SpinRps);
            Quaternion rot = ThrowMath.OrientationFor(r.Velocity, r.HyzerDegrees, r.NoseDegrees, spinSign);
            Vector3 p = r.Position, v = r.Velocity;
            float spin = r.SpinRps;
            Vector3 apex = p;
            points?.Add(p);
            for (float t = 0f; t < maxSeconds; t += Step)
            {
                Vector3 f = DiscFlight.Aero(spec, v, rot, spin, Step, out var roll);
                rot = roll * rot;
                v += (DiscFlight.Gravity + f / DiscFlight.Mass) * Step;
                p += v * Step;
                spin = Mathf.MoveTowards(spin, 0f, 0.3f * Step);
                points?.Add(p);
                if (p.y > apex.y) apex = p;
                if (toApex && v.y <= 0f) break;
                if (p.y < r.Position.y - 30f) break;
            }
            return apex;
        }
    }
}
