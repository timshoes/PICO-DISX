using System.Collections.Generic;
using DiscGolf.Core;
using DiscGolf.Flight;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Caddie mode: aim and pull, like a slingshot, for pointers (controller ray, hand ray, mouse in
    /// the Editor, or head gaze). This is how judges play in the PICO Emulator, so it is a full input
    /// mode, not a debug fallback.
    ///
    /// Aiming (Tim, 29 Dec): point at a spot in the sky, the top of the throw. The line shows the
    /// disc's climb up to that top, flown ahead with the real flight model, and only the climb: the
    /// fall is for the player to judge. Press, pull back (down) for power, and the top moves out
    /// along the line you aimed; pull sideways as well to tilt the disc for a curve. Let go to throw.
    /// Pointing at the ground instead aims a low throw at that spot. A quick press with no pull throws
    /// with the power the spot (or the basket) needs. Near the basket it putts at the chains.
    /// </summary>
    public class CaddieThrowSource : ThrowSourceBase
    {
        public override ThrowInputMode Mode => ThrowInputMode.Caddie;
        public override bool IsAvailable => true;   // always: it is the last resort in Auto
        public override bool IsBusy => _pressed;

        [Header("Other sources it borrows rays from")]
        public ControllerThrowSource Controller;
        public HandThrowSource Hands;

        [Header("Feel")]
        [Tooltip("Degrees of pull (pointing down from where you pressed) for full power.")]
        public float FullPowerDragDegrees = 18f;
        [Tooltip("A press released within this time with no pull throws with the power the target needs.")]
        public float TapSeconds = 1.0f;
        [Tooltip("Degrees of sideways pull for full hyzer or anhyzer.")]
        public float FullCurveDragDegrees = 20f;
        public float MaxHyzerDegrees = 20f;
        public float MinSpeed = 6f;
        public float MaxSpeed = 27f;
        [Tooltip("Launch angle when aiming at a spot on the ground (degrees).")]
        public float LoftDegrees = 9f;
        [Tooltip("Seconds for hold-to-charge to go from 0 to full power.")]
        public float ChargeSeconds = 1.1f;
        [Tooltip("Standing closer than this to the basket picks a putt automatically.")]
        public float AutoPuttDistance = 10f;
        [Tooltip("Power shown on the aim line before you press.")]
        [Range(0.1f, 1f)] public float PreviewPower = 0.55f;
        public LayerMask AimMask = ~0;

        [Header("Visuals")]
        public LineRenderer AimLine;
        public Transform Reticle;
        public Renderer ReticleRenderer;

        public ThrowType SelectedType = ThrowType.Backhand;
        public float Power { get; private set; }
        public float Curve { get; private set; }
        public Vector3 AimPoint { get; private set; }
        public string AimSource { get; private set; } = "-";
        /// <summary>Last thing worth telling the player, e.g. why a release didn't throw.</summary>
        public string Hint { get; private set; } = "";

        InputAction _press, _toggleType, _cycleDisc;
        bool _pressed;
        bool _dragged;
        bool _gazeCharge;         // aim is head gaze only: holding charges power
        bool _menuPress;          // this press began on a button: never a throw
        float _pressTime;
        Vector2 _pressAngles;     // yaw, pitch of the aim ray at press
        Vector3 _aimDir;          // aim line (sky aim) at press, or live before it
        Vector3 _lockedAim;       // ground spot at press (ground aim)
        bool _groundAim;          // pointing at the ground: a low throw at that spot
        bool _wasPressed;
        MaterialPropertyBlock _mpb;
        LineRenderer _pointer;
        readonly List<Vector3> _path = new List<Vector3>(256);
        float _lastPreviewPower = -1f; Vector3 _lastPreviewDir; Vector3 _lastPreviewFrom;
        Vector3 _apex;

        void OnEnable()
        {
            _press = new InputAction("CaddiePress", InputActionType.Button);
            _press.AddBinding("<XRController>{RightHand}/triggerPressed");
            _press.AddBinding("<XRController>{LeftHand}/triggerPressed");
            // OpenXR hand interaction (PICO Emulator eye-hand mode, and hands on headsets)
            _press.AddBinding("<HandInteraction>{RightHand}/pinchTouched");
            _press.AddBinding("<HandInteraction>{LeftHand}/pinchTouched");
            _press.AddBinding("<HandInteraction>{RightHand}/pointerActivated");
            _press.AddBinding("<HandInteraction>{LeftHand}/pointerActivated");
            _press.AddBinding("<Mouse>/leftButton");
            _press.AddBinding("<Keyboard>/space");
            _press.AddBinding("<Touchscreen>/primaryTouch/press");
            _press.AddBinding("<Gamepad>/buttonSouth");
            _press.Enable();

            _toggleType = new InputAction("CaddieType", InputActionType.Button);
            _toggleType.AddBinding("<Keyboard>/f");
            _toggleType.AddBinding("<XRController>{RightHand}/secondaryButton");
            _toggleType.AddBinding("<Gamepad>/buttonNorth");
            _toggleType.Enable();

            _cycleDisc = new InputAction("CaddieDisc", InputActionType.Button);
            _cycleDisc.AddBinding("<Keyboard>/tab");
            _cycleDisc.AddBinding("<XRController>{RightHand}/primaryButton");
            _cycleDisc.AddBinding("<Gamepad>/buttonWest");
            _cycleDisc.Enable();
            if (AimLine != null && SkyAim.LineMaterial == null) SkyAim.LineMaterial = AimLine.sharedMaterial;
            _mpb = new MaterialPropertyBlock();
        }

        void OnDisable()
        {
            _press?.Dispose();
            _toggleType?.Dispose();
            _cycleDisc?.Dispose();
        }

        protected override void OnActiveChanged(bool active)
        {
            _pressed = false;
            ShowVisuals(active);
            if (!active && _pointer != null) _pointer.enabled = false;
        }

        void ShowVisuals(bool on)
        {
            if (AimLine != null) AimLine.enabled = on;
            if (Reticle != null) Reticle.gameObject.SetActive(on);
        }

        bool PressHeld => _press.IsPressed() || (Hands != null && Hands.IsPinching);

        /// <summary>The real basket (not where eye gaze is resting).</summary>
        Transform BasketT => Hub.Basket != null ? Hub.Basket : Hub.AimTarget;
        float BasketDistance(Vector3 from) => BasketT != null ? Vector3.ProjectOnPlane(BasketT.position - from, Vector3.up).magnitude : 99f;
        DiscSpec Spec => Hub.Bag != null ? Hub.Bag.Selected : null;

        void Update()
        {
            if (!IsActiveSource || Rig == null) return;

            if (_toggleType.WasPressedThisFrame())
                SelectedType = SelectedType == ThrowType.Backhand ? ThrowType.Forehand : ThrowType.Backhand;
            if (_cycleDisc.WasPressedThisFrame() && Hub.Bag != null) Hub.Bag.CycleSelection();

            bool haveRay = TryGetAimRay(out var ray);
            bool held = PressHeld;
            bool began = (held || _press.WasPressedThisFrame()) && !_wasPressed;
            _wasPressed = held;
            UpdatePointer(haveRay, ray);

            // Any press that starts on (or right by) a card or hole button presses it and never throws,
            // whether it came from a trigger, a pinch or a click.
            if (began && !_pressed)
            {
                if (haveRay && DiscGolf.Course.HoleMenu.PressByRay(ray)) { _menuPress = true; return; }
                // A disc right under the basket: point at the basket and press to tap it in.
                var hole = DiscGolf.Course.HoleFlow.Current;
                if (hole != null && hole.TapInReady && haveRay && BasketT != null &&
                    Vector3.Angle(ray.direction, BasketT.position + Vector3.up * 0.9f - ray.origin) < 20f && hole.TapIn()) { _menuPress = true; return; }
                if (Hub.ThrowsLocked) Debug.Log($"[DISX] Press while throws locked ({Hub.LockReason})");
            }
            if (_menuPress) { if (!held) _menuPress = false; return; }
            // Pointing near the card: show the pointer, don't start a throw there.
            if (!_pressed && haveRay && DiscGolf.Course.HoleMenu.NearAny(ray, 14f)) { ShowVisuals(false); Power = 0f; return; }

            if (Hub.ThrowsLocked && !_pressed)
            {
                // One throw at a time: wait until the player is at the lie.
                ShowVisuals(false);
                Power = 0f;
                return;
            }
            ShowVisuals(true);
            if (!haveRay) return;
            Vector2 angles = Angles(ray.direction);

            if (!_pressed)
            {
                AimFrom(ray);
                Power = 0f;
                Curve = 0f;
                if (began)
                {
                    _pressed = true;
                    _dragged = false;
                    _pressTime = Time.time;
                    _pressAngles = angles;
                    _gazeCharge = AimSource == "head gaze";
                    Hint = "";
                }
            }
            else
            {
                float pull = _pressAngles.y - angles.y;              // pointing down = pulling back
                float side = Mathf.DeltaAngle(_pressAngles.x, angles.x);
                if (Mathf.Abs(pull) > 1.5f || Mathf.Abs(side) > 1.5f) _dragged = true;

                if (_gazeCharge && !_dragged)
                {
                    // Head gaze only: hold to charge, ping-pong so a late release isn't stuck at full.
                    Power = Mathf.PingPong((Time.time - _pressTime) / ChargeSeconds, 1f);
                }
                else
                {
                    // Slingshot: pulling back is power; pulling sideways tilts the disc (a gentle
                    // curve, never a full tilt by accident). Sideways alone gives no power.
                    Power = Mathf.Clamp01(Mathf.Max(pull, 0f) / FullPowerDragDegrees);
                    Curve = Mathf.Clamp(side / FullCurveDragDegrees, -1f, 1f) * Mathf.Clamp01(Power * 3f);
                }

                if (!held)
                {
                    _pressed = false;
                    if (Time.time - _pressTime < TapSeconds && Power < 0.08f)
                    {
                        // A quick press with no pull: the power the target needs. The forgiving way
                        // to play with a pointer (the emulator, a hand ray), where a pull is hard to judge.
                        Power = TapPower();
                        Curve = 0f;
                        Debug.Log($"[DISX] Caddie tap throw: {Power:0.00} power");
                        Throw();
                    }
                    else if (Power > 0.05f) Throw();
                    else Hint = "No throw: pull back further before letting go, or tap to throw";
                }
            }

            UpdateVisuals();
        }

        /// <summary>Set the aim from the pointer: a line into the sky, or a spot on the ground.</summary>
        void AimFrom(Ray ray)
        {
            _aimDir = ray.direction;
            _groundAim = false;
            AimPoint = ray.origin + ray.direction * 30f;
            if (ray.direction.y < -0.02f)
            {
                Vector3 spot = FindLanding(ray, out bool onGround);
                if (onGround && Vector3.Distance(spot, ray.origin) < 90f)
                {
                    _groundAim = true;
                    _lockedAim = spot;
                    AimPoint = spot;
                }
            }
        }

        bool TryGetAimRay(out Ray ray)
        {
            if (Controller != null && Controller.TryGetAimRay(out ray)) { AimSource = "ray from " + Controller.AimDeviceName; return true; }

            if (Hands != null && Hands.IsAvailable)
            {
                Vector3 shoulder = Rig.HeadPosition + Vector3.down * 0.2f + Rig.BodyRight * (RightHanded ? 0.18f : -0.18f);
                Vector3 dir = Hands.PalmWorld.position - shoulder;
                ray = new Ray(Hands.PalmWorld.position, dir.normalized);
                AimSource = "hand ray";
                return true;
            }

            var cam = Rig.Head;
            if (!XRRig.XRActive && Mouse.current != null && cam != null)
            {
                ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
                AimSource = "mouse";
                return true;
            }

            if (cam != null)
            {
                ray = new Ray(cam.transform.position, cam.transform.forward);
                AimSource = "head gaze";
                return true;
            }
            ray = default;
            return false;
        }

        static Vector2 Angles(Vector3 dir)
        {
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            return new Vector2(yaw, pitch);
        }

        Vector3 FindLanding(Ray ray, out bool onGround)
        {
            onGround = false;
            if (Physics.Raycast(ray, out var hit, 250f, AimMask, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<DiscFlight>() == null)
            { onGround = true; return hit.point; }
            Vector3 flat = Vector3.ProjectOnPlane(ray.direction, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Rig.BodyForward;
            return new Vector3(ray.origin.x, 0f, ray.origin.z) + flat.normalized * 60f;
        }

        /// <summary>Where the disc leaves the hand: off the throwing shoulder, pulled in if that is inside rock.</summary>
        Vector3 ReleasePoint
        {
            get
            {
                Vector3 head = Rig.HeadPosition;
                Vector3 want = head + Rig.BodyForward * 0.35f + Vector3.down * 0.35f +
                               Rig.BodyRight * (RightHanded ? 0.15f : -0.15f);
                Vector3 d = want - head;
                if (Physics.SphereCast(head, 0.06f, d.normalized, out var hit, d.magnitude, AimMask, QueryTriggerInteraction.Ignore) &&
                    hit.collider.GetComponentInParent<DiscFlight>() == null)
                    return head + d.normalized * Mathf.Max(0.05f, hit.distance - 0.05f);
                return want;
            }
        }

        bool IsPutt(Vector3 from) => BasketDistance(from) < AutoPuttDistance;

        /// <summary>The release for this power and curve, from the current aim. Shared by the aim line and the throw.</summary>
        ThrowRelease MakeRelease(float power, float curve)
        {
            Vector3 from = ReleasePoint;
            var spec = Spec;
            bool putt = IsPutt(from);
            var type = putt ? ThrowType.Putt : SelectedType;
            float speed = putt ? Mathf.Lerp(3f, 15f, power) : Mathf.Lerp(MinSpeed, MaxSpeed, Mathf.Pow(power, 0.8f));
            float hyzer = putt ? 0f : curve * MaxHyzerDegrees;
            float spin = ThrowMath.SpinRps(speed, type, RightHanded);
            Vector3 dir;
            if (putt && BasketT != null)
            {
                // Putts are thrown at the chains, not lofted: chain height plus a small arc that
                // grows with distance, along where you point.
                Vector3 flat = Vector3.ProjectOnPlane(_aimDir, Vector3.up);
                float loft = SkyAim.PuttLoft(from, BasketT.position + Vector3.up * 1.05f, LoftDegrees);
                // Pointing well up or down still changes the height a little.
                loft += Mathf.Clamp(SkyAim.Pitch(_aimDir) - loft, -8f, 8f) * 0.25f;
                dir = Lofted(flat, loft);
            }
            else if (_groundAim)
                dir = Lofted(Vector3.ProjectOnPlane(_lockedAim - from, Vector3.up), LoftDegrees);
            else
                dir = SkyAim.LaunchDirection(_aimDir, spec, from, speed, hyzer, -1f, spin);
            if (!putt && _tapYaw != 0f) dir = Quaternion.AngleAxis(_tapYaw, Vector3.up) * dir;
            Vector3 v = dir * speed;
            return new ThrowRelease
            {
                Position = from, RawVelocity = v, Velocity = v, SpinRps = spin,
                HyzerDegrees = hyzer, NoseDegrees = -1f, Type = type, Source = ThrowInputMode.Caddie,
            };
        }

        static Vector3 Lofted(Vector3 flat, float loft)
        {
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
            flat.Normalize();
            return Quaternion.AngleAxis(-loft, Vector3.Cross(Vector3.up, flat)) * flat;
        }

        /// <summary>How far to the side a quick press is turned, degrees, so the disc's own curve brings it back to the line.</summary>
        float _tapYaw;

        /// <summary>Power for a quick press: what the ground spot, or else the basket, needs (flown ahead).</summary>
        float TapPower()
        {
            _tapYaw = 0f;
            Vector3 from = ReleasePoint;
            float dist = _groundAim ? Vector3.ProjectOnPlane(_lockedAim - from, Vector3.up).magnitude : BasketDistance(from);
            if (IsPutt(from))
            {
                Vector3 chains = BasketT.position + Vector3.up * 1.05f;
                float loft = SkyAim.Pitch(MakeRelease(0.5f, 0f).Velocity);
                return Mathf.Clamp01((SkyAim.PuttSpeed(Spec, from, chains, loft, RightHanded) - 3f) / 12f);
            }
            var spec = Spec;
            if (spec == null) return 0.5f;
            float groundY = from.y - 1.45f;
            float lo = 0.05f, hi = 1f;
            for (int i = 0; i < 8; i++)
            {
                float mid = (lo + hi) * 0.5f;
                float carry = SkyAim.Carry(spec, MakeRelease(mid, 0f), groundY);
                if (carry < dist) lo = mid; else hi = mid;
            }
            float power = (lo + hi) * 0.5f;
            var r = MakeRelease(power, 0f);
            Vector3 land = SkyAim.Landing(spec, r, groundY) - from;
            _tapYaw = Mathf.Clamp(-Vector3.SignedAngle(Vector3.ProjectOnPlane(r.Velocity, Vector3.up), Vector3.ProjectOnPlane(land, Vector3.up), Vector3.up), -20f, 20f);
            return power;
        }

        void Throw()
        {
            var release = MakeRelease(Power, Curve);
            _tapYaw = 0f;
            var disc = Hub.Bag != null ? Hub.Bag.SpawnSelected(release.Position, Quaternion.identity) : null;
            Hub.ReturnLieDiscToBag();
            if (disc == null) return;
            Debug.Log($"[DISX] Caddie: {(_groundAim ? "ground aim" : "sky aim")} pitch {SkyAim.Pitch(_aimDir):0}°, launch {SkyAim.Pitch(release.Velocity):0}°, power {Power:0.00}, basket {BasketDistance(release.Position):0.0} m");
            Hub.Submit(release, disc);
            _lastPreviewPower = -1f;
        }

        /// <summary>A thin pointer from the hand while it is near the card or a button, so you can see what you will press.</summary>
        void UpdatePointer(bool haveRay, Ray ray)
        {
            bool near = haveRay && AimSource != "head gaze" && DiscGolf.Course.HoleMenu.NearAny(ray, 25f);
            if (!near) { if (_pointer != null) _pointer.enabled = false; return; }
            if (_pointer == null)
            {
                _pointer = new GameObject("Menu Pointer").AddComponent<LineRenderer>();
                _pointer.transform.SetParent(transform, false);
                if (AimLine != null) _pointer.sharedMaterial = AimLine.sharedMaterial;
                _pointer.widthMultiplier = 0.004f;
                _pointer.positionCount = 2;
                _pointer.numCapVertices = 2;
                _pointer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            bool on = DiscGolf.Course.HoleMenu.Hovering(ray, out var p);
            Vector3 end = on ? p : ray.origin + ray.direction * 1.2f;
            _pointer.enabled = true;
            _pointer.SetPosition(0, ray.origin);
            _pointer.SetPosition(1, end);
            var c = on ? new Color(1f, 0.85f, 0.3f, 1f) : new Color(1f, 1f, 1f, 0.6f);
            _pointer.startColor = c; _pointer.endColor = c;
            _pointer.widthMultiplier = on ? 0.006f : 0.003f;
        }

        void UpdateVisuals()
        {
            float power = _pressed ? Mathf.Max(Power, 0.05f) : PreviewPower;
            Vector3 from = ReleasePoint;
            bool changed = Mathf.Abs(power - _lastPreviewPower) > 0.005f || Vector3.Angle(_aimDir, _lastPreviewDir) > 0.25f ||
                           (from - _lastPreviewFrom).sqrMagnitude > 0.0004f || _pressed;
            if (changed && Spec != null)
            {
                _lastPreviewPower = power; _lastPreviewDir = _aimDir; _lastPreviewFrom = from;
                var r = MakeRelease(power, _pressed ? Curve : 0f);
                bool putt = r.Type == ThrowType.Putt;
                _apex = FlightPredict.ToApex(Spec, r, _path, 4f, !putt);
                if (putt)
                {
                    // A putt shows its whole short path, up to the basket.
                    float reach = BasketDistance(from);
                    for (int i = 1; i < _path.Count; i++)
                        if (Vector3.ProjectOnPlane(_path[i] - from, Vector3.up).magnitude > reach || _path[i].y < from.y - 1.6f)
                        { _path.RemoveRange(i + 1, _path.Count - i - 1); break; }
                    _apex = _path[_path.Count - 1];
                }
            }
            if (AimLine != null)
            {
                int n = Mathf.Min(_path.Count, 120);
                AimLine.positionCount = n;
                for (int i = 0; i < n; i++) AimLine.SetPosition(i, _path[Mathf.RoundToInt(i * (_path.Count - 1) / Mathf.Max(1f, n - 1f))]);
            }
            if (Reticle != null)
            {
                // The top of the climb: a ring facing you, growing and warming with power.
                Reticle.position = _apex;
                Vector3 toEye = Rig.HeadPosition - _apex;
                if (toEye.sqrMagnitude > 1e-4f) Reticle.rotation = Quaternion.FromToRotation(Vector3.up, toEye.normalized);
                float dist = toEye.magnitude;
                float s = Mathf.Clamp(dist * 0.035f, 0.25f, 2.5f) * (0.8f + Power * 0.6f);
                Reticle.localScale = new Vector3(s, 0.01f, s);
                if (ReticleRenderer != null)
                {
                    ReticleRenderer.GetPropertyBlock(_mpb);
                    _mpb.SetColor("_BaseColor", Color.Lerp(new Color(1f, 1f, 1f, 0.8f), new Color(1f, 0.35f, 0.2f, 0.9f), Power));
                    ReticleRenderer.SetPropertyBlock(_mpb);
                }
            }
        }

        public override string Status =>
            $"aim by {AimSource}, {SelectedType}, disc {(Hub != null && Hub.Bag != null ? Hub.Bag.Selected.Name : "-")}" +
            (Hub != null && Hub.ThrowsLocked && !_pressed ? $", waiting: {Hub.LockReason}" :
             _pressed ? $", power {Power * 100f:0}% curve {Curve:+0.00;-0.00}"
                      : (Hint.Length > 0 ? ", " + Hint : ", point at the top of the throw, press, pull back, let go"));
    }
}
