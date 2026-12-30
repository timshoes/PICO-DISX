using System;
using DiscGolf.Throwing;
using UnityEngine;

namespace DiscGolf.Flight
{
    /// <summary>
    /// A light flight model driven by the four flight numbers. Lift and drag follow the usual
    /// thin-disc coefficients; turn and fade are applied as a roll of the disc around its flight path
    /// (high-speed turn early, low-speed fade late), which is what the flight numbers describe.
    /// Sprint 1 keeps it simple; Sprint 2 tunes it against real flight charts.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class DiscFlight : MonoBehaviour
    {
        public static Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
        public static Vector3 Wind = Vector3.zero;

        const float AirDensity = 1.23f;
        const float Area = 0.0346f;      // 21 cm disc
        const float Radius = 0.105f;
        const float CL0 = 0.10f, CLa = 1.4f;
        const float CD0 = 0.08f, CDa = 2.72f, Alpha0 = -4f * Mathf.Deg2Rad;

        public DiscSpec Spec;
        [Tooltip("Child that spins for show; the physics body itself never spins.")]
        public Transform Visual;

        public enum State { Held, Flying, Rolling, Resting }
        public State Current { get; private set; } = State.Held;
        public ThrowRelease Release { get; private set; }
        public Vector3 LaunchPoint { get; private set; }
        public float FlightTime { get; private set; }
        /// <summary>True once the basket caught this disc.</summary>
        public bool InBasket { get; private set; }
        public bool IsLoose => Current == State.Flying || Current == State.Rolling;
        public float HorizontalDistance =>
            Vector3.ProjectOnPlane(transform.position - LaunchPoint, Vector3.up).magnitude;

        /// <summary>Raised once when the disc comes to rest.</summary>
        public event Action<DiscFlight> Landed;

        /// <summary>
        /// A loose disc struck something (ground, rock, tree, pole): the disc, the contact point, the
        /// surface normal, the speed into the surface (m/s) and the collider. For sounds, puffs and
        /// vibration only; play never depends on it.
        /// </summary>
        public static event Action<DiscFlight, Vector3, Vector3, float, Collider> Impact;
        float _lastImpact = -1f;

        Rigidbody _rb;
        float _spinRps;
        float _restTimer;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.mass = 0.175f;
            _rb.useGravity = false;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            // A rolling disc turns about 50 rad/s at 5 m/s; the default cap of 7 rad/s made rollers
            // skid and spin in place instead of rolling.
            _rb.maxAngularVelocity = 120f;
            SetHeld();
        }

        public void SetHeld()
        {
            Current = State.Held;
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            Park();
            _spinRps = 0f;
        }

        public void Launch(ThrowRelease release)
        {
            Release = release;
            LaunchPoint = release.Position;
            FlightTime = 0f;
            _restTimer = 0f;
            InBasket = false;
            float spinSign = Mathf.Sign(release.SpinRps == 0 ? 1 : release.SpinRps);
            transform.SetPositionAndRotation(release.Position,
                ThrowMath.OrientationFor(release.Velocity, release.HyzerDegrees, release.NoseDegrees, spinSign));
            _rb.isKinematic = false;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.freezeRotation = true;     // attitude is driven by the flight model while airborne
            _rb.linearVelocity = release.Velocity;
            _rb.angularVelocity = Vector3.zero;
            _spinRps = release.SpinRps;
            Current = State.Flying;
        }

        /// <summary>The basket caught the disc: stop it in the tray and count it as landed.</summary>
        public void Catch(Vector3 restPoint, Quaternion restRotation)
        {
            if (!IsLoose) return;
            InBasket = true;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            Park();
            transform.SetPositionAndRotation(restPoint, restRotation);
            Current = State.Resting;
            Landed?.Invoke(this);
        }

        /// <summary>
        /// Stop simulating and stay put. Interpolation is turned off: an interpolated kinematic body
        /// keeps its world pose, so it would ignore the course moving under it (the disc looked
        /// glued to the player while the course slid to the next lie).
        /// </summary>
        void Park()
        {
            _rb.interpolation = RigidbodyInterpolation.None;
            _rb.isKinematic = true;
        }

        /// <summary>Chains slowed the disc but didn't hold it.</summary>
        public void Slow(float factor)
        {
            if (!IsLoose) return;
            _rb.linearVelocity *= factor;
        }

        void FixedUpdate()
        {
            if (Current == State.Held || _rb.isKinematic) return;
            float dt = Time.fixedDeltaTime;
            _rb.AddForce(Gravity * _rb.mass, ForceMode.Force);

            if (Current == State.Flying)
            {
                FlightTime += dt;
                ApplyAerodynamics(dt);
            }

            _spinRps = Mathf.MoveTowards(_spinRps, 0f, (Current == State.Flying ? 0.3f : 6f) * dt);

            if (Current != State.Flying)
            {
                if (_rb.linearVelocity.sqrMagnitude < 0.04f && _rb.angularVelocity.sqrMagnitude < 0.25f)
                {
                    _restTimer += dt;
                    if (_restTimer > 0.5f && Current != State.Resting)
                    {
                        Current = State.Resting;
                        Park();
                        Landed?.Invoke(this);
                    }
                }
                else _restTimer = 0f;
            }

            // Safety: fell off the world
            if (transform.position.y < -50f && Current != State.Resting)
            {
                Current = State.Resting;
                Park();
                Landed?.Invoke(this);
            }
        }

        void Update()
        {
            // At rest (in the tray, or parked on the ground) the spin winds down instead of running on.
            if (Current == State.Resting && _spinRps != 0f)
                _spinRps = Mathf.MoveTowards(_spinRps, 0f, Mathf.Max(3f, Mathf.Abs(_spinRps) * 2.5f) * Time.deltaTime);
            if (Visual != null && Mathf.Abs(_spinRps) > 0.01f)
                Visual.Rotate(Vector3.up, _spinRps * 360f * Time.deltaTime, Space.Self); // + = clockwise from above
        }

        void ApplyAerodynamics(float dt)
        {
            Vector3 f = Aero(Spec, _rb.linearVelocity, transform.rotation, _spinRps, dt, out var roll);
            _rb.AddForce(f, ForceMode.Force);
            if (roll != Quaternion.identity) _rb.MoveRotation(roll * _rb.rotation);
        }

        public const float Mass = 0.175f;

        /// <summary>
        /// The flight model, shared with <see cref="FlightPredict"/> so the aim line shows what the
        /// disc will really do: the air force on the disc (N) and the roll it makes this step (turn
        /// and fade, about the flight path).
        /// </summary>
        public static Vector3 Aero(DiscSpec spec, Vector3 velocity, Quaternion rotation, float spinRps, float dt, out Quaternion roll)
        {
            roll = Quaternion.identity;
            Vector3 air = velocity - Wind;
            float speed = air.magnitude;
            if (speed < 0.1f) return Vector3.zero;
            Vector3 vDir = air / speed;
            Vector3 n = rotation * Vector3.up;
            var Spec = spec;
            float _spinRps = spinRps;

            float alpha = -Mathf.Asin(Mathf.Clamp(Vector3.Dot(vDir, n), -1f, 1f));
            float glideScale = 0.55f + Spec.Glide * 0.09f;
            float cl = (CL0 + CLa * alpha) * glideScale;
            float speedRatingDrag = Mathf.Lerp(1.15f, 0.75f, (Spec.Speed - 1f) / 13f);
            float cd = (CD0 * speedRatingDrag) + CDa * (alpha - Alpha0) * (alpha - Alpha0);
            float q = 0.5f * AirDensity * speed * speed * Area;

            Vector3 liftDir = Vector3.ProjectOnPlane(n, vDir);
            if (liftDir.sqrMagnitude > 1e-6f) liftDir.Normalize();

            // Turn and fade as a roll about the flight path.
            float designSpeed = 8f + Spec.Speed * 1.6f;          // speed at which the disc flies "straight"
            float s = speed / designSpeed;
            float highSpeed = Mathf.Clamp01((s - 0.85f) / 0.4f);  // early, fast part of the flight
            float lowSpeed = Mathf.Clamp01((0.75f - s) / 0.5f);   // late, slow part of the flight
            float rollRate = Spec.Turn * 14f * highSpeed + Spec.Fade * 16f * lowSpeed; // deg/s, + = right side up
            float spinSign = _spinRps >= 0f ? 1f : -1f;
            if (Mathf.Abs(rollRate) > 0.01f) roll = Quaternion.AngleAxis(rollRate * spinSign * dt, vDir);
            return liftDir * (q * cl) - vDir * (q * cd);
        }

        void OnCollisionEnter(Collision collision)
        {
            RaiseImpact(collision);
            if (Current != State.Flying) return;
            Current = State.Rolling;
            _rb.freezeRotation = false;
            // How much the disc stands on its edge: 0 = flat, 1 = upright.
            Vector3 n = transform.up;
            float edge = 1f - Mathf.Abs(Vector3.Dot(n, Vector3.up));
            // On its edge it rolls: turn it about its own axis at the speed that matches its travel
            // (no slipping), in the direction it is moving. Flat, it keeps a little of its spin.
            Vector3 v = _rb.linearVelocity;
            Vector3 rollW = Vector3.Cross(Vector3.up, v) / Radius;
            float roll = Vector3.Dot(rollW, n) * Mathf.Clamp01((edge - 0.25f) * 2f);
            float spin = _spinRps * Mathf.PI * 2f * -0.2f * (1f - edge);
            _rb.angularVelocity = n * (roll + spin);
            _rb.linearDamping = Mathf.Lerp(0.6f, 0.08f, edge);
            _rb.angularDamping = Mathf.Lerp(1.5f, 0.15f, edge);
            if (edge > 0.5f) Debug.Log($"[DISX] Disc landed on its edge ({edge:0.00}), rolling at {v.magnitude:0.0} m/s");
        }

        /// <summary>Tell listeners about a real hit (not the small knocks of a roll settling).</summary>
        void RaiseImpact(Collision collision)
        {
            if (Impact == null || !IsLoose || collision.contactCount == 0) return;
            var c = collision.GetContact(0);
            Vector3 rel = collision.relativeVelocity;
            float speed = Mathf.Max(Mathf.Abs(Vector3.Dot(rel, c.normal)), rel.magnitude * 0.5f);
            if (speed < 1.2f || Time.time - _lastImpact < 0.15f) return;
            _lastImpact = Time.time;
            Impact(this, c.point, c.normal, speed, collision.collider);
        }
    }
}
