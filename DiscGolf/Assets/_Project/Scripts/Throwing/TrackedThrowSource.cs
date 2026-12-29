using DiscGolf.Flight;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Shared grab, hold and release logic for sources that track a real hand or controller:
    /// close the grip (a pinch for hands) near the bag or the disc on the ground to take a disc,
    /// swing, open the grip to release. Release velocity comes from the <see cref="VelocityWindow"/>
    /// of the grab point (the hand, not the disc centre, so a wrist turn doesn't fling the disc
    /// sideways). Hand tracking often loses the fingers mid-swing, so a fast swing also releases
    /// when tracking drops or when the arm brakes into the follow-through.
    /// </summary>
    public abstract class TrackedThrowSource : ThrowSourceBase
    {
        [Header("Grip (0 = open, 1 = closed)")]
        [Range(0f, 1f)] public float GrabThreshold = 0.7f;
        [Range(0f, 1f)] public float ReleaseThreshold = 0.5f;

        [Header("Release velocity")]
        [Tooltip("Seconds of motion before the release used for velocity.")]
        public float VelocityWindowSeconds = 0.1f;
        [Tooltip("If tracking is lost for longer than this while holding a still disc, the disc goes back.")]
        public float LostTrackingGrace = 0.3f;
        [Tooltip("When the disc leaves the hand: by itself at the apex of a strong swing, as the grip opens mid-swing, or when fully open.")]
        public ReleaseJudge Judge = new ReleaseJudge();

        [Header("How the disc sits in the hand")]
        public Vector3 HoldPositionOffset = new Vector3(0f, -0.03f, 0.06f);
        public Vector3 HoldEulerOffset = Vector3.zero;

        [Header("Picking up the disc from the ground")]
        public float PickUpRadius = 0.25f;
        [Tooltip("Reach toward the disc on the ground (within this many degrees, seen from your head) and pinch: it flies to your hand.")]
        public float FlyToHandAngle = 12f;
        public float FlyToHandRange = 12f;
        public float FlyToHandSeconds = 0.3f;

        [Header("Holding out of view")]
        [Tooltip("Hands farther than this from the view direction (degrees) are out of the tracking cameras; an open hand there is ignored.")]
        public float HandViewAngle = 75f;
        [Tooltip("Hands closer to the head than this (m), e.g. a disc pulled to the chest, are treated as out of view.")]
        public float MinViewDistance = 0.25f;

        protected DiscFlight Held;
        readonly VelocityWindow _window = new VelocityWindow();
        bool _gripLatched;          // grip closed (with hysteresis)
        int _openFrames;
        Pose _flyFrom;
        float _flyT = 1f;
        float _targetTime;
        float _lostTime;
        Pose _lastPalm;
        Vector3 _lastPalmNormal;
        Vector3 _lastGrabPoint;

        public override bool IsBusy => Held != null;
        public override DiscFlight HeldDisc => Held != null ? Held : HoveringDisc;
        /// <summary>A disc called from the ground, waiting at the hand for a pinch.</summary>
        public DiscFlight HoveringDisc { get; private set; }
        /// <summary>The hand is reaching toward the disc on the ground (pinch now to fly it in).</summary>
        public bool TargetingLieDisc { get; private set; }
        public float Grip { get; private set; }
        public bool Tracked { get; private set; }
        public string LastReleaseReason { get; private set; } = "-";

        /// <summary>Palm pose in world space and the direction out of the palm.</summary>
        protected abstract bool TryGetPalm(out Pose palm, out Vector3 palmNormal);
        /// <summary>0 = fully open hand or released grip, 1 = closed pinch or full grip.</summary>
        protected abstract float ReadGrip();

        /// <summary>Where the disc is held: the pinch point for hands, the palm for controllers.</summary>
        protected virtual Vector3 GrabPoint(Pose palm) => palm.position;

        /// <summary>Pose of the held disc.</summary>
        protected virtual Pose HoldPose(Pose palm, Vector3 palmNormal)
        {
            Quaternion rot = palm.rotation * Quaternion.Euler(HoldEulerOffset);
            return new Pose(palm.position + palm.rotation * HoldPositionOffset, rot);
        }

        protected override void OnActiveChanged(bool active)
        {
            if (!active) DropHeld("source switched");
        }

        protected virtual void Update()
        {
            if (!IsActiveSource) return;
            double now = Time.timeAsDouble;
            Judge.MaxSpeed = Hub.WobbleClampSpeed;

            Tracked = TryGetPalm(out var palm, out var palmNormal);
            if (!Tracked)
            {
                if (Held != null)
                {
                    // Tracking usually drops in the fastest part of a throw: treat that as the release.
                    var lost = Judge.Step(now, false, Grip, false, Rig != null ? Rig.BodyForward : Vector3.forward, _lastGrabPoint);
                    if (lost.Kind != ReleaseJudge.Kind.None) { Release(lost); return; }
                    // Otherwise keep holding: the disc waits in the hand until tracking comes back.
                    _lostTime += Time.deltaTime;
                }
                return;
            }
            _lostTime = 0f;
            _lastPalm = palm;
            _lastPalmNormal = palmNormal;
            Vector3 grabPoint = GrabPoint(palm);
            _lastGrabPoint = grabPoint;

            Grip = ReadGrip();
            bool wasLatched = _gripLatched;
            if (!_gripLatched && Grip >= GrabThreshold) _gripLatched = true;
            else if (_gripLatched && Grip <= ReleaseThreshold)
            {
                // Fingers out of the headset cameras' view (disc at the chest, arm behind you) are
                // guessed by the tracker and often read as open: only trust an open hand in view,
                // and for two frames in a row.
                if (Held == null || InView(grabPoint)) { if (++_openFrames >= 2) _gripLatched = false; }
                else _openFrames = 0;
            }
            else _openFrames = 0;

            if (Hub.Bag != null && Held == null) Hub.Bag.ReportHand(grabPoint);

            if (Held == null) HidePreview();
            if (Held == null)
            {
                TargetingLieDisc = Hub.LieDisc != null && !Hub.ThrowsLocked && PointingAt(grabPoint, Hub.LieDisc.transform.position);
                _targetTime = TargetingLieDisc ? _targetTime + Time.deltaTime : 0f;
                // Reaching toward the disc on the ground calls it: it flies up and waits at your hand.
                if (HoveringDisc == null && _targetTime > 0.15f) StartHover();
                if (HoveringDisc != null)
                {
                    var at = FlyPose(HoldPose(palm, palmNormal));
                    HoveringDisc.transform.SetPositionAndRotation(at.position, at.rotation);
                }
                if (_gripLatched && !wasLatched && !Hub.ThrowsLocked) TryGrab(grabPoint);
                return;
            }

            // Holding: the disc follows the hand, and the window records the grab point.
            var hold = FlyPose(HoldPose(palm, palmNormal));
            Held.transform.SetPositionAndRotation(hold.position, hold.rotation);
            Vector3 bodyFwd = Rig != null ? Rig.BodyForward : Vector3.forward;
            _window.Add(now, grabPoint);
            Judge.Add(now, grabPoint, hold.rotation * Vector3.up, bodyFwd);
            DrawSkyPreview(hold.position);
            if (_flyT < 1f) return;  // still flying in from the ground
            var d = Judge.Step(now, true, Grip, !_gripLatched, bodyFwd, grabPoint);
            if (d.Kind != ReleaseJudge.Kind.None) Release(d);
        }

        /// <summary>Is a point inside the headset cameras' comfortable tracking view?</summary>
        bool InView(Vector3 point)
        {
            if (Rig == null || Rig.Head == null) return true;
            Vector3 head = Rig.HeadPosition;
            Vector3 to = point - head;
            if (to.magnitude < MinViewDistance) return false;
            return Vector3.Angle(Rig.Head.transform.forward, to) < HandViewAngle;
        }

        /// <summary>Is the hand reaching toward <paramref name="target"/> (seen from the head)?</summary>
        bool PointingAt(Vector3 grabPoint, Vector3 target)
        {
            if (Rig == null) return false;
            Vector3 head = Rig.HeadPosition;
            Vector3 toTarget = target - head;
            if (toTarget.magnitude > FlyToHandRange) return false;
            return Vector3.Angle(grabPoint - head, toTarget) < FlyToHandAngle;
        }

        /// <summary>While the disc flies from the ground, blend from where it lay to the hand.</summary>
        Pose FlyPose(Pose hold)
        {
            if (_flyT >= 1f) return hold;
            _flyT = Mathf.Min(1f, _flyT + Time.deltaTime / Mathf.Max(FlyToHandSeconds, 0.01f));
            float e = _flyT * _flyT * (3f - 2f * _flyT);
            return new Pose(Vector3.Lerp(_flyFrom.position, hold.position, e), Quaternion.Slerp(_flyFrom.rotation, hold.rotation, e));
        }

        void StartHover()
        {
            var lie = Hub.LieDisc;
            if (lie == null) return;
            Hub.PickUpLieDisc();
            HoveringDisc = lie;
            _flyFrom = new Pose(lie.transform.position, lie.transform.rotation);
            _flyT = 0f;
            Debug.Log($"[DISX] {Mode}: {lie.Spec.Name} flies to the hand");
        }

        void TryGrab(Vector3 grabPoint)
        {
            // A disc waiting at the hand: pinch to hold it (unless the hand is in the bag).
            if (HoveringDisc != null)
            {
                if (Hub.Bag != null && Hub.Bag.TryTake(grabPoint, out var fromBag))
                {
                    Destroy(HoveringDisc.gameObject);
                    HoveringDisc = null;
                    Held = fromBag;
                    _flyT = 1f;
                }
                else
                {
                    Held = HoveringDisc;
                    HoveringDisc = null;
                }
                _window.Clear();
                BeginHold();
                return;
            }
            // A hand in the bag takes from the bag (and the disc on the ground goes back in).
            if (Hub.Bag != null && Hub.Bag.TryTake(grabPoint, out var disc))
            {
                Hub.ReturnLieDiscToBag();
                Held = disc;
                _flyT = 1f;
                _window.Clear();
                BeginHold();
                return;
            }
            // The disc on the ground at your lie can be picked up, or reached for: it flies to the hand.
            var lie = Hub.LieDisc;
            if (lie == null) return;
            bool close = Vector3.Distance(grabPoint, lie.transform.position) < PickUpRadius;
            if (!close && !PointingAt(grabPoint, lie.transform.position)) return;
            Hub.PickUpLieDisc();
            Held = lie;
            _window.Clear();
            BeginHold();
            _flyFrom = new Pose(lie.transform.position, lie.transform.rotation);
            _flyT = close ? 1f : 0f;
            Debug.Log($"[DISX] {Mode}: picked up {lie.Spec.Name} from the ground{(close ? "" : " (flew to the hand)")}");
        }

        void Release(ReleaseJudge.Decision d)
        {
            var disc = Held;
            Held = null;
            _gripLatched = false;
            string reason = d.Reason;
            LastReleaseReason = reason;
            bool ok = d.HasVelocity;
            Vector3 v = d.Velocity;
            double at = d.Time;
            if (d.Kind == ReleaseJudge.Kind.Apex) Hub.NoteAutoRelease();
            float travel = _window.PathLength(at, 0.4f);
            Vector3 bodyFwd = Rig != null ? Rig.BodyForward : Vector3.forward;
            var type = ThrowMath.Classify(v, _lastPalmNormal, travel, bodyFwd, RightHanded);
            float spin = ThrowMath.SpinRps(v.magnitude * Hub.ArmSpeedScale, type, RightHanded);
            ThrowMath.ReleaseAngles(v, d.DiscUp, spin, out float hyzer, out float nose);
            // Drives fly where the player aimed (the top of the throw, where they look); the swing
            // gives the power and the tilt. Short putts keep the hand's own line: there the release is the skill.
            if (ok && !_shortPutt && Rig != null && Rig.Head != null && v.magnitude > 1.5f)
            {
                float speed = v.magnitude;
                v = SkyAim.LaunchDirection(SkyAimDirection, disc.Spec, disc.transform.position, Mathf.Min(speed, Hub.WobbleClampSpeed) * Hub.ArmSpeedScale, hyzer, nose, spin) * speed;
            }
            HidePreview();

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
            if (ok && !_shortPutt) _lastSpeed = Mathf.Min(v.magnitude, Hub.WobbleClampSpeed) * Hub.ArmSpeedScale;
            Debug.Log($"[DISX] {Mode}: release ({reason}) at {v.magnitude:0.0} m/s, swing peak {d.PeakSpeed:0.0}");
            _window.Clear();
            Hub.Submit(release, disc);
        }

        [Header("Aiming at the sky")]
        [Tooltip("With a putter this close to the basket (m), the player times the release and aims with the hand; otherwise the disc goes where you look, released for you at the top of the swing.")]
        public float ShortPuttDistance = 3f;
        [Tooltip("Speed the aim line assumes before the swing (m/s); it then follows your last throw.")]
        public float PreviewSpeed = 16f;

        bool _shortPutt;
        float _lastSpeed = -1f;
        LineRenderer _preview;
        readonly System.Collections.Generic.List<Vector3> _previewPath = new System.Collections.Generic.List<Vector3>(256);
        float _nextPreview;

        /// <summary>Where the player is aiming: the top of the throw, along their gaze.</summary>
        Vector3 SkyAimDirection => Rig.Head.transform.forward;

        void BeginHold()
        {
            Judge.Begin(Time.timeAsDouble);
            var b = Hub.Basket != null ? Hub.Basket : Hub.AimTarget;
            float dist = b != null && Rig != null ? Vector3.ProjectOnPlane(b.position - Rig.HeadPosition, Vector3.up).magnitude : 99f;
            _shortPutt = Held != null && Held.Spec != null && Held.Spec.Speed <= 3f && dist < ShortPuttDistance;
            Judge.AutoApex = !_shortPutt;
            if (_shortPutt) Debug.Log($"[DISX] {Mode}: short putt from {dist:0.0} m, you time the release");
        }

        /// <summary>The climb of the throw from the hand up to its top, along where you look.</summary>
        void DrawSkyPreview(Vector3 from)
        {
            if (_shortPutt || Rig == null || Rig.Head == null || Held == null || Held.Spec == null) { HidePreview(); return; }
            if (_preview == null)
            {
                _preview = new GameObject("Sky Aim Line").AddComponent<LineRenderer>();
                _preview.transform.SetParent(transform, false);
                _preview.sharedMaterial = SkyAim.LineMaterial;
                _preview.widthMultiplier = 0.03f;
                _preview.numCapVertices = 2;
                _preview.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _preview.enabled = SkyAim.LineMaterial != null;
            if (Time.time < _nextPreview) return;
            _nextPreview = Time.time + 0.05f;
            float speed = _lastSpeed > 0f ? _lastSpeed : PreviewSpeed;
            float spin = ThrowMath.SpinRps(speed, ThrowType.Backhand, RightHanded);
            Vector3 dir = SkyAim.LaunchDirection(SkyAimDirection, Held.Spec, from, speed, 0f, 0f, spin);
            var r = new ThrowRelease { Position = from, Velocity = dir * speed, RawVelocity = dir * speed, SpinRps = spin };
            FlightPredict.ToApex(Held.Spec, r, _previewPath, 4f, true);
            _preview.positionCount = _previewPath.Count;
            for (int i = 0; i < _previewPath.Count; i++) _preview.SetPosition(i, _previewPath[i]);
        }

        void HidePreview() { if (_preview != null && _preview.enabled) _preview.enabled = false; }

        public override void ClearHand()
        {
            if (HoveringDisc != null) Destroy(HoveringDisc.gameObject);
            HoveringDisc = null;
        }

        void DropHeld(string why)
        {
            ClearHand();
            if (Held == null) return;
            Debug.Log($"[DISX] {Mode}: {why}, disc returned to the bag");
            Destroy(Held.gameObject);
            Held = null;
            _window.Clear();
        }

        protected string PoseStatus =>
            Tracked
                ? $"grip {Grip:0.00}{(Held != null ? " HOLDING " + Held.Spec.Name : "")}, last release: {LastReleaseReason}"
                : "not tracked";
    }
}
