using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>Pure functions shared by every throw source: throw type, release angles, spin.</summary>
    public static class ThrowMath
    {
        public const float PuttMaxSpeed = 4.5f;     // raw hand speed, m/s
        public const float PuttMaxTravel = 0.35f;   // metres of hand travel in the last 0.4 s

        /// <summary>
        /// Tell backhand, forehand and putt apart.
        /// Putt: slow, short arm travel. Forehand: palm faces up or forward at release and the hand
        /// moves out from the dominant side. Backhand: palm faces in or down and the hand sweeps
        /// across the body toward the dominant side.
        /// </summary>
        public static ThrowType Classify(Vector3 velocity, Vector3 palmNormal, float armTravel,
            Vector3 bodyForward, bool rightHanded)
        {
            float speed = velocity.magnitude;
            if (speed < PuttMaxSpeed || armTravel < PuttMaxTravel) return ThrowType.Putt;

            Vector3 fwd = Vector3.ProjectOnPlane(bodyForward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            Vector3 dominantSide = Vector3.Cross(Vector3.up, fwd) * (rightHanded ? 1f : -1f);

            Vector3 vDir = velocity / Mathf.Max(speed, 1e-4f);
            float across = Vector3.Dot(vDir, dominantSide);   // >0: sweeping toward the throwing side (backhand)
            float palmUp = Vector3.Dot(palmNormal, Vector3.up);
            float palmFwd = Vector3.Dot(palmNormal, fwd);
            float palmIn = -Vector3.Dot(palmNormal, dominantSide); // palm facing across the body

            float forehandScore = palmUp * 1.0f + palmFwd * 0.6f - across * 0.8f;
            float backhandScore = palmIn * 0.8f - palmUp * 0.5f + across * 1.0f;
            return forehandScore > backhandScore ? ThrowType.Forehand : ThrowType.Backhand;
        }

        /// <summary>+1 for clockwise seen from above (right-hand backhand), -1 for counter-clockwise.</summary>
        public static float SpinSign(ThrowType type, bool rightHanded)
        {
            float s = type == ThrowType.Forehand ? -1f : 1f;
            return rightHanded ? s : -s;
        }

        /// <summary>
        /// Spin rate that a real throw of this speed would roughly have: about 40 rpm for every m/s.
        /// Players measured by Koch et al. 2024 (AIP Advances 14, 105125): 740 to 800 rpm at 20 m/s,
        /// 1090 to 1150 at 25 to 26 m/s.
        /// </summary>
        public static float SpinRps(float speed, ThrowType type, bool rightHanded)
        {
            float rps = type == ThrowType.Putt ? 4f + speed * 0.5f : speed * 0.67f;
            return Mathf.Clamp(rps, 2f, 22f) * SpinSign(type, rightHanded);
        }

        /// <summary>
        /// Release angles from the disc's up vector at release.
        /// Nose: positive when the leading edge is above the flight path.
        /// Hyzer: positive when the outside edge is down for this spin direction.
        /// </summary>
        public static void ReleaseAngles(Vector3 velocity, Vector3 discUp, float spinSign,
            out float hyzerDegrees, out float noseDegrees)
        {
            Vector3 vDir = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : Vector3.forward;
            noseDegrees = -Mathf.Asin(Mathf.Clamp(Vector3.Dot(vDir, discUp), -1f, 1f)) * Mathf.Rad2Deg;

            Vector3 right = Vector3.Cross(Vector3.up, vDir);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();
            Vector3 upPerp = Vector3.Cross(vDir, right).normalized;
            // roll > 0: right side of the disc is up (left side down)
            float roll = Mathf.Atan2(-Vector3.Dot(discUp, right), Vector3.Dot(discUp, upPerp)) * Mathf.Rad2Deg;
            hyzerDegrees = roll * Mathf.Sign(spinSign);
        }

        /// <summary>Disc orientation that matches a set of release angles; used by Caddie mode.</summary>
        public static Quaternion OrientationFor(Vector3 velocity, float hyzerDegrees, float noseDegrees, float spinSign)
        {
            Vector3 vDir = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : Vector3.forward;
            Quaternion look = Quaternion.LookRotation(vDir, Vector3.up);
            float roll = hyzerDegrees * Mathf.Sign(spinSign);
            // pitch up by nose (negative X rotation), then roll so the right side lifts for roll > 0
            return look * Quaternion.Euler(-noseDegrees, 0f, roll);
        }

        /// <summary>Rotate a launch direction toward a target by at most <paramref name="maxDegrees"/> (horizontal only).</summary>
        public static Vector3 AimAssist(Vector3 velocity, Vector3 from, Vector3 target, float maxDegrees)
        {
            if (maxDegrees <= 0f) return velocity;
            Vector3 flatV = Vector3.ProjectOnPlane(velocity, Vector3.up);
            Vector3 flatT = Vector3.ProjectOnPlane(target - from, Vector3.up);
            if (flatV.sqrMagnitude < 1e-4f || flatT.sqrMagnitude < 1e-4f) return velocity;
            float angle = Vector3.SignedAngle(flatV, flatT, Vector3.up);
            if (Mathf.Abs(angle) > maxDegrees * 3f) return velocity; // clearly aiming elsewhere: leave it alone
            float nudge = Mathf.Clamp(angle, -maxDegrees, maxDegrees);
            return Quaternion.AngleAxis(nudge, Vector3.up) * velocity;
        }
    }
}
