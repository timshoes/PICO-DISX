using DiscGolf.Flight;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Shared grab, hold and release logic for sources that track a real hand or controller:
    /// close the grip (a pinch for hands) near the bag or the disc on the ground to take a disc,
    /// swing, and let go. <see cref="ReleaseJudge"/> finds the exact moment and how the hand was
    /// moving; the disc then flies along the hand's own path, at the hand's own speed, with the tilt
    /// it had in the hand. A throw that can't be trusted doesn't fly: the disc waits at the hand.
    /// </summary>
    public abstract class TrackedThrowSource : ThrowSourceBase
    {
        [Header("Grip (0 = open, 1 = closed)")]
        [Range(0f, 1f)] public float GrabThreshold = 0.7f;
        [Tooltip("The grip has let go when it eases below this. The exact moment is found afterwards, so this need not be early.")]
        [Range(0f, 1f)] public float LetGoGrip = 0.45f;

        [Header("Release")]
        public ReleaseJudge Judge = new ReleaseJudge();
        [Tooltip("How much of the disc's nose angle against its flight path counts. Neither a controller nor hand tracking shows exactly how the disc lies in the fingers, so all of it would stall good throws. 1 = all.")]
        [Range(0f, 1f)] public float NoseShare = 0.35f;
        [Tooltip("The disc appears as far along its flight as the time it took to notice the release, up to this (s).")]
        public float CatchUpSeconds = 0.06f;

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
        bool _gripLatched;          // grip closed (with hysteresis)
        int _openFrames;
        Pose _flyFrom;
        float _flyT = 1f;
        float _targetTime;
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

        /// <summary>The grip can be believed even when the hand is out of sight (a real button).</summary>
        protected virtual bool GripTrusted => false;
        /// <summary>The headset's own estimate of the hand's velocity in world space, if it has one.</summary>
        protected virtual bool TryGetDeviceVelocity(out Vector3 velocity) { velocity = default; return false; }
        /// <summary>Is the disc held for a forehand? By default judged from the palm and the swing.</summary>
        protected virtual bool IsForehand(ReleaseJudge.Decision d)
        {
            Vector3 fwd = Rig != null ? Rig.BodyForward : Vector3.forward;
            return ThrowMath.Classify(d.Velocity, _lastPalmNormal, 1f, fwd, RightHanded) == ThrowType.Forehand;
        }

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
            double now = _now = SampleTime();
            Judge.SelfRelease = Hub.SelfRelease;
            Vector3 bodyFwd = Rig != null ? Rig.BodyForward : Vector3.forward;

            Tracked = TryGetPalm(out var palm, out var palmNormal);
            Vector3 grabPoint = Tracked ? GrabPoint(palm) : _lastGrabPoint;
            bool wasLatched = _gripLatched;
            if (Tracked || GripTrusted)
            {
                Grip = ReadGrip();
                if (!_gripLatched && Grip >= GrabThreshold) _gripLatched = true;
                else if (_gripLatched && Grip <= LetGoGrip)
                {
                    // Fingers out of the headset cameras' view (disc at the chest, arm behind you) are
                    // guessed by the tracker and often read as open: only trust an open hand in view,
                    // and for two frames in a row. A real button is always right.
                    if (GripTrusted) _gripLatched = false;
                    else if (Held == null || InView(grabPoint)) { if (++_openFrames >= 2) _gripLatched = false; }
                    else _openFrames = 0;
                }
                else _openFrames = 0;
            }
            if (!Tracked)
            {
                // Out of sight: the disc waits in the hand until it is seen again, or is let go.
                if (Held == null) return;
                _goneFor = IsAvailable || Mode != ThrowInputMode.Controller ? 0f : _goneFor + Time.deltaTime;
                if (_goneFor > 2.5f) { _goneFor = 0f; _gripLatched = false; DropHeld("nothing in the hand any more"); Hub.Tell("The controller is off, so the disc went back in the bag."); return; }
                var lost = Judge.Step(now, false, !_gripLatched, bodyFwd);
                if (lost.Kind != ReleaseJudge.Kind.None) Release(lost);
                return;
            }
            _lastPalmNormal = palmNormal;
            _lastGrabPoint = grabPoint;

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

            // Holding: the disc follows the hand, and the judge records it.
            var hold = FlyPose(HoldPose(palm, palmNormal));
            Held.transform.SetPositionAndRotation(hold.position, hold.rotation);
            bool hasV = TryGetDeviceVelocity(out var deviceV);
            Judge.Add(new HandTrack.Sample
            {
                T = now, P = grabPoint, R = palm.rotation, DiscUp = hold.rotation * Vector3.up, Grip = Grip,
                DeviceV = deviceV, HasDeviceV = hasV,
            }, bodyFwd);
            DrawPreview(hold.position);
            var d = Judge.Step(now, true, !_gripLatched, bodyFwd);
            if (d.Kind != ReleaseJudge.Kind.None) Release(d);
        }

        double _now;
        float _goneFor;
        bool _loggedHz;
        static readonly System.Collections.Generic.List<UnityEngine.XR.XRDisplaySubsystem> s_Displays = new System.Collections.Generic.List<UnityEngine.XR.XRDisplaySubsystem>();

        /// <summary>
        /// The time this frame's hand position belongs to. The headset gives positions for the moments
        /// its screen refreshes, which are evenly spaced; the game's own clock jitters by a few
        /// milliseconds, which would read as speed. So step in whole refreshes and follow the clock slowly.
        /// </summary>
        double SampleTime()
        {
            double clock = Time.timeAsDouble;
            float hz = 0f;
            SubsystemManager.GetSubsystems(s_Displays);
            foreach (var d in s_Displays) if (d.running && d.TryGetDisplayRefreshRate(out var r) && r > 30f) { hz = r; break; }
            if (!_loggedHz) { _loggedHz = true; Debug.Log($"[DISX] {Mode}: display refresh {hz:0} Hz"); }
            if (hz <= 0f || _now <= 0.0) return clock;
            double period = 1.0 / hz, t = _now + System.Math.Max(1.0, System.Math.Round((clock - _now) / period)) * period;
            double drift = clock - t;
            return System.Math.Abs(drift) > period * 1.5 ? System.Math.Max(clock, _now + 1e-4) : t + drift * 0.02;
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
                    _flyT = 1f;
                }
                BeginHold();
                return;
            }
            // A hand in the bag takes from the bag (and the disc on the ground goes back in).
            if (Hub.Bag != null && Hub.Bag.TryTake(grabPoint, out var disc))
            {
                Hub.ReturnLieDiscToBag();
                Held = disc;
                _flyT = 1f;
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
            BeginHold();
            _flyFrom = new Pose(lie.transform.position, lie.transform.rotation);
            _flyT = close ? 1f : 0f;
            Debug.Log($"[DISX] {Mode}: picked up {lie.Spec.Name} from the ground{(close ? "" : " (flew to the hand)")}");
        }

        void Release(ReleaseJudge.Decision d)
        {
            var disc = Held;
            _gripLatched = false;
            HidePreview();
            LastReleaseReason = d.Reason;
            Vector3 bodyFwd = Rig != null ? Rig.BodyForward : Vector3.forward;
            float speed = d.Velocity.magnitude;
            Vector3 flat = Vector3.ProjectOnPlane(d.Velocity, Vector3.up);

            // Throws that should not count: the disc stays with the player, waiting at the hand.
            string problem = d.Problem;
            if (Hub.ThrowsLocked) problem = "Wait a moment: " + Hub.LockReason + ".";
            else if (string.IsNullOrEmpty(problem))
            {
                if (speed < Hub.MinThrowSpeed) problem = "Grip again to take the disc.";
                else if (flat.magnitude > 2f && Vector3.Angle(flat, bodyFwd) > 115f && !TowardBasket(flat))
                    problem = "You let go behind you, so it doesn't count.\nLet go as your hand passes your body.";
            }
            if (!string.IsNullOrEmpty(problem))
            {
                Held = null;
                HoveringDisc = disc;
                _flyT = 1f;
                ThrowRecorder.Save(Judge.Track, d, default, disc, Mode, RightHanded, bodyFwd, problem);
                Hub.Tell(problem);
                return;
            }
            Held = null;

            bool forehand = IsForehand(d);
            var type = IsPutt(disc, speed) ? ThrowType.Putt : forehand ? ThrowType.Forehand : ThrowType.Backhand;
            float sense = ThrowMath.SpinSign(forehand ? ThrowType.Forehand : ThrowType.Backhand, RightHanded);
            float wrist = Vector3.Dot(d.Turn, d.DiscUp) / (2f * Mathf.PI) * sense;
            float spin = ThrowMath.SpinFromSwing(speed, wrist) * sense;
            ThrowMath.ReleaseAngles(d.Velocity, d.DiscUp, spin, out float hyzer, out float nose);

            // The release is noticed a moment after it happened: the disc starts where it left the
            // hand and is moved on by that moment, so it never looks stuck to the hand.
            Vector3 centre = Vector3.ClampMagnitude(disc.transform.position - _lastGrabPoint, 0.2f);
            Vector3 from = d.Position + centre;
            float late = Mathf.Clamp((float)(d.Noticed - d.Time), 0f, CatchUpSeconds);
            Vector3 at = from + d.Velocity * late;
            if (Physics.Linecast(from, at, out var hit, ~0, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(disc.transform)) at = from;

            var release = new ThrowRelease
            {
                Position = at,
                RawVelocity = d.Velocity,
                Velocity = d.Velocity,
                SpinRps = spin,
                HyzerDegrees = hyzer,
                NoseDegrees = Mathf.Clamp(nose * NoseShare, -5f, 9f),
                WobbleDegrees = ThrowMath.WobbleFrom(d.Turn, d.DiscUp, spin),
                Type = type,
                Source = Mode,
                OnTheGreen = OnTheGreen(disc),
                LateBy = d.LateBy,
                WristRps = wrist,
            };
            if (type != ThrowType.Putt) _lastSpeed = speed;
            Debug.Log($"[DISX] {Mode}: release ({d.Reason}) at {speed:0.0} m/s, fingers opened {d.LateBy * 1000f:0} ms after, noticed {(d.Noticed - d.Opened) * 1000.0:0} ms later, wrist {wrist:0.0} rps, fit {d.FitError * 1000f:0.0} mm");
            ThrowRecorder.Save(Judge.Track, d, release, disc, Mode, RightHanded, bodyFwd, "");
            if (Mode == ThrowInputMode.Controller) ThrowHaptics.Pulse(RightHanded, 0.3f + 0.35f * Mathf.Clamp01(speed / 15f), 0.06f);
            Hub.Submit(release, disc);
        }

        /// <summary>Roughly toward the basket, so a glance away mid-swing doesn't spoil a good throw.</summary>
        bool TowardBasket(Vector3 flat) =>
            Hub.Basket != null && Vector3.Angle(flat, Vector3.ProjectOnPlane(Hub.Basket.position - _lastGrabPoint, Vector3.up)) < 90f;

        bool IsPutt(DiscFlight disc, float speed) => speed < ThrowMath.PuttMaxSpeed || OnTheGreen(disc);

        /// <summary>A putter in the hand, close to the basket.</summary>
        bool OnTheGreen(DiscFlight disc) =>
            (disc.Spec != null && disc.Spec.Speed <= 3f && Hub.Basket != null &&
            Vector3.ProjectOnPlane(Hub.Basket.position - _lastGrabPoint, Vector3.up).magnitude < 12f);

        [Header("Aim line (a guide only: it never steers the disc)")]
        [Tooltip("Speed the aim line assumes before the first swing (m/s); it then follows your last throw.")]
        public float FirstPreviewSpeed = 12f;
        [Tooltip("The share of the arc the line shows, by length.")]
        [Range(0.1f, 1f)] public float PreviewShare = 0.5f;

        float _lastSpeed = -1f;
        LineRenderer _preview;
        readonly System.Collections.Generic.List<Vector3> _previewPath = new System.Collections.Generic.List<Vector3>(256);
        float _nextPreview, _previewPitch = 10f;

        void BeginHold()
        {
            Judge.Begin(_now);
            if (Mode == ThrowInputMode.Controller) ThrowHaptics.Pulse(RightHanded, 0.2f, 0.03f);
        }

        /// <summary>The first half of a throw like your last one, toward where you look.</summary>
        void DrawPreview(Vector3 from)
        {
            if (Rig == null || Rig.Head == null || Held == null || Held.Spec == null) { HidePreview(); return; }
            // Out of the way during the swing itself.
            if (Judge.Track.Count > 3 && Judge.Track.TryMotion(Judge.Track.Last.T, Judge.FitHalf, out var m) && m.Velocity.magnitude > 2.5f) { HidePreview(); return; }
            if (_preview == null)
            {
                _preview = new GameObject("Aim Line").AddComponent<LineRenderer>();
                _preview.transform.SetParent(transform, false);
                _preview.sharedMaterial = SkyAim.LineMaterial;
                _preview.widthMultiplier = 0.03f;
                _preview.numCapVertices = 2;
                _preview.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (Time.time < _nextPreview) return;
            _nextPreview = Time.time + 0.1f;
            _preview.enabled = SkyAim.LineMaterial != null;
            float speed = (_lastSpeed > 0f ? _lastSpeed : FirstPreviewSpeed) * (OnTheGreen(Held) ? 1f : Hub.PowerCalibration);
            float spin = ThrowMath.SpinRps(speed, ThrowType.Backhand, RightHanded);
            Vector3 dir = SkyAim.Refine(ref _previewPitch, Rig.Head.transform.forward, Held.Spec, from, speed, spin);
            var r = new ThrowRelease { Position = from, Velocity = dir * speed, RawVelocity = dir * speed, SpinRps = spin };
            FlightPredict.ToApex(Held.Spec, r, _previewPath, 6f, false, 1.5f);
            SkyAim.KeepShare(_previewPath, from.y - 1f, PreviewShare);
            _preview.positionCount = _previewPath.Count;
            for (int i = 0; i < _previewPath.Count; i++) _preview.SetPosition(i, _previewPath[i]);
        }

        void HidePreview() { if (_preview != null && _preview.enabled) _preview.enabled = false; }

        public override void ClearHand()
        {
            if (HoveringDisc != null) Destroy(HoveringDisc.gameObject);
            HoveringDisc = null;
            if (Held != null) Destroy(Held.gameObject);
            Held = null;
            HidePreview();
        }

        void DropHeld(string why)
        {
            if (Held != null) Debug.Log($"[DISX] {Mode}: {why}, disc returned to the bag");
            ClearHand();
        }

        protected string PoseStatus =>
            Tracked
                ? $"grip {Grip:0.00}{(Held != null ? " HOLDING " + Held.Spec.Name : "")}, last release: {LastReleaseReason}"
                : "not tracked";
    }
}
