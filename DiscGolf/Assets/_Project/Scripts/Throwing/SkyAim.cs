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
            // Trial flights, each guess on the straight line between the closest low and high ones.
            float gotLo = lo * 0.5f, gotHi = hi * 0.6f;
            for (int i = 0; i < 6; i++)
            {
                float got = ApexPitch(spec, from, Dir(flat, theta) * speed, hyzer, nose, spinRps);
                if (Mathf.Abs(got - target) < 0.15f) break;
                if (got < target) { lo = theta; gotLo = got; } else { hi = theta; gotHi = got; }
                float t = gotHi - gotLo > 1e-3f ? (target - gotLo) / (gotHi - gotLo) : 0.5f;
                theta = Mathf.Lerp(lo, hi, Mathf.Clamp(t, 0.1f, 0.9f));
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

        /// <summary>
        /// One step toward the launch angle of <see cref="LaunchDirection"/>, for a line redrawn many
        /// times: a single trial flight each time, carrying on from the last angle.
        /// </summary>
        public static Vector3 Refine(ref float theta, Vector3 aimDir, DiscSpec spec, Vector3 from, float speed, float spinRps)
        {
            Vector3 flat = Vector3.ProjectOnPlane(aimDir, Vector3.up);
            flat = flat.sqrMagnitude < 1e-6f ? Vector3.forward : flat.normalized;
            float target = Mathf.Clamp(Pitch(aimDir), MinApexPitch, MaxApexPitch);
            float got = ApexPitch(spec, from, Dir(flat, theta) * speed, 0f, 0f, spinRps);
            theta = Mathf.Clamp(theta + Mathf.Clamp(target - got, -12f, 12f), MinLaunch, MaxLaunch);
            return Dir(flat, theta);
        }

        /// <summary>
        /// Keep the first part of a path, by length (Tim: the aim line shows half of the arc, so the
        /// player looks toward the target but judges the rest).
        /// </summary>
        public static void KeepShare(List<Vector3> path, float groundY, float share = 0.5f)
        {
            for (int i = 1; i < path.Count; i++)
                if (path[i].y < groundY) { path.RemoveRange(i + 1, path.Count - i - 1); break; }
            float total = 0f;
            for (int i = 1; i < path.Count; i++) total += Vector3.Distance(path[i - 1], path[i]);
            float left = total * share;
            for (int i = 1; i < path.Count; i++)
            {
                float step = Vector3.Distance(path[i - 1], path[i]);
                if (step >= left)
                {
                    path[i] = Vector3.Lerp(path[i - 1], path[i], left / Mathf.Max(step, 1e-4f));
                    path.RemoveRange(i + 1, path.Count - i - 1);
                    return;
                }
                left -= step;
            }
        }

        /// <summary>Where a throw comes down, flying it ahead to <paramref name="groundY"/> with no obstacles.</summary>
        public static Vector3 Landing(DiscSpec spec, ThrowRelease r, float groundY)
        {
            FlightPredict.ToApex(spec, r, s_Scratch, 8f, false);
            Vector3 last = r.Position;
            foreach (var p in s_Scratch)
            {
                if (p.y < groundY) break;
                last = p;
            }
            return last;
        }

        /// <summary>How far (flat, m) a throw lands, flying it ahead to <paramref name="groundY"/> with no obstacles.</summary>
        public static float Carry(DiscSpec spec, ThrowRelease r, float groundY) =>
            Vector3.ProjectOnPlane(Landing(spec, r, groundY) - r.Position, Vector3.up).magnitude;

        /// <summary>How far up a putt is thrown, degrees: at the chains, plus a small arc that grows with distance.</summary>
        public static float PuttLoft(Vector3 from, Vector3 chains, float most = 9f)
        {
            float dist = Vector3.ProjectOnPlane(chains - from, Vector3.up).magnitude;
            return Mathf.Atan2(chains.y - from.y, Mathf.Max(dist, 0.3f)) * Mathf.Rad2Deg + Mathf.Clamp(dist * 0.9f, 0f, most);
        }

        /// <summary>
        /// The speed (m/s) that brings a putt of this loft into the middle of the chains, found by
        /// flying it ahead. Between 4 and 14: slower falls short of anything, faster blows through.
        /// </summary>
        public static float PuttSpeed(DiscSpec spec, Vector3 from, Vector3 chains, float loft, bool rightHanded = true)
        {
            Vector3 flat = Vector3.ProjectOnPlane(chains - from, Vector3.up);
            float dist = flat.magnitude;
            if (dist < 0.3f) return 4f;
            Vector3 dir = Dir(flat / dist, loft);
            // From close up let it drop a little on the way: a soft toss into the lower chains, not a slam.
            float drop = Mathf.Lerp(0.28f, 0.05f, dist / 6f);
            float lo = 4f, hi = 14f;
            for (int i = 0; i < 8; i++)
            {
                float mid = (lo + hi) * 0.5f;
                var r = new ThrowRelease { Position = from, Velocity = dir * mid, RawVelocity = dir * mid, NoseDegrees = -1f, SpinRps = ThrowMath.SpinRps(mid, ThrowType.Putt, rightHanded) };
                FlightPredict.ToApex(spec, r, s_Scratch, 3f, false);
                bool low = true;
                foreach (var p in s_Scratch)
                    if (Vector3.ProjectOnPlane(p - from, Vector3.up).magnitude >= dist) { low = p.y < chains.y - drop; break; }
                if (low) lo = mid; else hi = mid;
            }
            return hi;
        }
    }
}
