using DiscGolf.Flight;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Shared grab, hold and release logic for sources that track a real hand or controller:
    /// close the grip near the bag to take a disc, swing, open the grip to release. Release
    /// velocity comes from the <see cref="VelocityWindow"/>, not the last frame.
    /// </summary>
    public abstract class TrackedThrowSource : ThrowSourceBase
    {
        [Header("Grip (0 = open, 1 = closed)")]
        [Range(0f, 1f)] public float GrabThreshold = 0.7f;
        [Range(0f, 1f)] public float ReleaseThreshold = 0.4f;

        [Header("Release velocity")]
        [Tooltip("Seconds of motion before the release used for velocity.")]
        public float VelocityWindowSeconds = 0.1f;
        [Tooltip("If tracking is lost for longer than this while holding, the disc goes back (practice).")]
        public float LostTrackingGrace = 0.3f;

        [Header("How the disc sits in the hand")]
        public Vector3 HoldPositionOffset = new Vector3(0f, -0.03f, 0.06f);
        public Vector3 HoldEulerOffset = Vector3.zero;

        protected DiscFlight Held;
        readonly VelocityWindow _window = new VelocityWindow();
        bool _gripLatched;          // grip closed (with hysteresis)
        float _lostTime;
        Pose _lastPalm;
        Vector3 _lastPalmNormal;

        public override bool IsBusy => Held != null;
        public float Grip { get; private set; }
        public bool Tracked { get; private set; }

        /// <summary>Palm pose in world space and the direction out of the palm.</summary>
        protected abstract bool TryGetPalm(out Pose palm, out Vector3 palmNormal);
        /// <summary>0 = fully open hand or released grip, 1 = closed fist or full grip.</summary>
        protected abstract float ReadGrip();

        protected override void OnActiveChanged(bool active)
        {
            if (!active) DropHeld("source switched");
        }

        protected virtual void Update()
        {
            if (!IsActiveSource) return;
            double now = Time.timeAsDouble;

            Tracked = TryGetPalm(out var palm, out var palmNormal);
            if (!Tracked)
            {
                if (Held != null)
                {
                    _lostTime += Time.deltaTime;
                    if (_lostTime > LostTrackingGrace) DropHeld("tracking lost while holding");
                }
                return;
            }
            _lostTime = 0f;
            _lastPalm = palm;
            _lastPalmNormal = palmNormal;

            Grip = ReadGrip();
            bool wasLatched = _gripLatched;
            if (!_gripLatched && Grip >= GrabThreshold) _gripLatched = true;
            else if (_gripLatched && Grip <= ReleaseThreshold) _gripLatched = false;

            if (Hub.Bag != null && Held == null) Hub.Bag.ReportHand(palm.position);

            if (Held == null)
            {
                if (_gripLatched && !wasLatched && !Hub.ThrowsLocked && Hub.Bag != null && Hub.Bag.TryTake(palm.position, out var disc))
                {
                    Held = disc;
                    _window.Clear();
                }
                return;
            }

            // Holding: the disc follows the palm, and the window records the motion.
            Quaternion holdRot = palm.rotation * Quaternion.Euler(HoldEulerOffset);
            Held.transform.SetPositionAndRotation(palm.position + palm.rotation * HoldPositionOffset, holdRot);
            _window.Add(now, Held.transform.position);

            if (!_gripLatched) Release(now);
        }

        void Release(double now)
        {
            var disc = Held;
            Held = null;
            bool ok = _window.TryEstimate(now, VelocityWindowSeconds, Hub.WobbleClampSpeed, out var v, out _);
            float travel = _window.PathLength(now, 0.4f);
            Vector3 bodyFwd = Rig != null ? Rig.BodyForward : Vector3.forward;
            var type = ThrowMath.Classify(v, _lastPalmNormal, travel, bodyFwd, RightHanded);
            float spin = ThrowMath.SpinRps(v.magnitude * Hub.ArmSpeedScale, type, RightHanded);
            ThrowMath.ReleaseAngles(v, disc.transform.up, spin, out float hyzer, out float nose);

            var release = new ThrowRelease
            {
                Position = disc.transform.position,
                RawVelocity = v,
                Velocity = v,
                SpinRps = spin,
                HyzerDegrees = hyzer,
                NoseDegrees = nose,
                Type = type,
                Source = Mode,
                IsPractice = !ok,
            };
            _window.Clear();
            Hub.Submit(release, disc);
        }

        void DropHeld(string why)
        {
            if (Held == null) return;
            Debug.Log($"[DISX] {Mode}: {why}, disc returned to the bag");
            Destroy(Held.gameObject);
            Held = null;
            _window.Clear();
        }

        protected string PoseStatus =>
            Tracked
                ? $"palm ({_lastPalm.position.x:0.00},{_lastPalm.position.y:0.00},{_lastPalm.position.z:0.00}) grip {Grip:0.00}{(Held != null ? " HOLDING " + Held.Spec.Name : "")}"
                : "not tracked";
    }
}
