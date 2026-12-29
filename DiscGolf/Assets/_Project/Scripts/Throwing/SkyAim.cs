using System.Collections.Generic;
using DiscGolf.Flight;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Aiming at the sky (Tim, 29 Dec): the player picks a spot in the air, the high point of the
    /// throw, by pointing (Caddie) or looking (hands and controllers). The game launches the disc so
    /// its climb tops out on that line; the power of the throw decides how far along it the top is,
    /// and so where the disc comes down. The aim line shows only the climb, up to the top: how the
    /// disc falls after that is for the player to judge.
    /// </summary>
    public static class SkyAim
    {
        /// <summary>Aim lines below this pitch (degrees) are treated as this: a low line drive.</summary>
        public const float MinApexPitch = 2f;
        public const float MaxApexPitch = 40f;
        /// <summary>Launch angles are kept in this range (degrees above level).</summary>
        public const float MinLaunch = -6f, MaxLaunch = 50f;

        /// <summary>Material for aim lines (set by Caddie mode from its own line).</summary>
        public static Material LineMaterial;

        static readonly List<Vector3> s_Scratch = new List<Vector3>(256);

        /// <summary>Pitch of a direction above level, degrees.</summary>
        public static float Pitch(Vector3 dir) => Mathf.Asin(Mathf.Clamp(dir.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;

        /// <summary>
        /// The launch direction that puts the top of the climb on the aimed line, for this disc,
        /// speed and tilt. Found by flying the throw ahead (a few quick trial flights).
        /// </summary>
        public static Vector3 LaunchDirection(Vector3 aimDir, DiscSpec spec, Vector3 from, float speed, float hyzer, float nose, float spinRps)
        {
            Vector3 flat = Vector3.ProjectOnPlane(aimDir, Vector3.up);
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
            flat.Normalize();
            float target = Mathf.Clamp(Pitch(aimDir), MinApexPitch, MaxApexPitch);
            float lo = MinLaunch, hi = MaxLaunch;
            // Ballistic first guess: the top of a parabola launched at theta sits at atan(tan(theta) / 2).
            float theta = Mathf.Clamp(Mathf.Atan(2f * Mathf.Tan(target * Mathf.Deg2Rad)) * Mathf.Rad2Deg, lo, hi);
            if (spec == null || speed < 1f) return Dir(flat, theta);
            for (int i = 0; i < 9; i++)
            {
                float got = ApexPitch(spec, from, Dir(flat, theta) * speed, hyzer, nose, spinRps);
                if (got < target) lo = theta; else hi = theta;
                theta = (lo + hi) * 0.5f;
            }
            return Dir(flat, theta);
        }

        static Vector3 Dir(Vector3 flat, float pitch) =>
            Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, flat)) * flat;

        static float ApexPitch(DiscSpec spec, Vector3 from, Vector3 v, float hyzer, float nose, float spin)
        {
            var r = new ThrowRelease { Position = from, Velocity = v, RawVelocity = v, HyzerDegrees = hyzer, NoseDegrees = nose, SpinRps = spin };
            Vector3 apex = FlightPredict.ToApex(spec, r, null, 4f, true);
            Vector3 d = apex - from;
            float run = new Vector2(d.x, d.z).magnitude;
            if (run < 0.05f) return Pitch(v);   // a throw that never climbs
            return Mathf.Atan2(d.y, run) * Mathf.Rad2Deg;
        }

        /// <summary>How far (flat, m) a throw lands, flying it ahead to <paramref name="groundY"/> with no obstacles.</summary>
        public static float Carry(DiscSpec spec, ThrowRelease r, float groundY)
        {
            FlightPredict.ToApex(spec, r, s_Scratch, 8f, false);
            Vector3 last = r.Position;
            foreach (var p in s_Scratch)
            {
                if (p.y < groundY) break;
                last = p;
            }
            return Vector3.ProjectOnPlane(last - r.Position, Vector3.up).magnitude;
        }
    }
}
