using DiscGolf.Core;
using DiscGolf.Flight;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Caddie mode: aim and flick, like a slingshot. Point at a landing spot (controller ray, hand
    /// ray, mouse in the Editor, or head gaze), press, then drag: how far you drag sets power, and
    /// how far sideways you drag bends the throw (hyzer or anhyzer). Let go to throw. Dragging
    /// sideways alone still throws. Only when the aim is head gaze with nothing to drag with does
    /// holding the press charge power instead. This is how judges will play in the PICO Emulator, so it is a full
    /// input mode, not a debug fallback.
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
        [Tooltip("Degrees of drag (down and/or sideways) for full power.")]
        public float FullPowerDragDegrees = 18f;
        [Tooltip("A press released within this time with no drag throws to where you point.")]
        public float TapSeconds = 1.0f;
        [Tooltip("Degrees of sideways drag for full hyzer or anhyzer.")]
        public float FullCurveDragDegrees = 15f;
        public float MaxHyzerDegrees = 35f;
        public float MinSpeed = 6f;
        public float MaxSpeed = 27f;
        public float LoftDegrees = 9f;
        [Tooltip("Seconds for hold-to-charge to go from 0 to full power.")]
        public float ChargeSeconds = 1.1f;
        [Tooltip("Standing closer than this to the basket picks a putt automatically.")]
        public float AutoPuttDistance = 10f;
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
        float _pressTime;
        Vector2 _pressAngles;     // yaw, pitch of the aim ray at press
        Vector3 _lockedAim;       // landing point locked at press
        MaterialPropertyBlock _mpb;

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
        }

        void ShowVisuals(bool on)
        {
            if (AimLine != null) AimLine.enabled = on;
            if (Reticle != null) Reticle.gameObject.SetActive(on);
        }

        bool PressHeld => _press.IsPressed() || (Hands != null && Hands.IsPinching);

        void Update()
        {
            if (!IsActiveSource || Rig == null) return;

            if (_toggleType.WasPressedThisFrame())
                SelectedType = SelectedType == ThrowType.Backhand ? ThrowType.Forehand : ThrowType.Backhand;
            if (_cycleDisc.WasPressedThisFrame() && Hub.Bag != null) Hub.Bag.CycleSelection();

            // A pinch or trigger while pointing at a card or hole button presses it, never throws.
            if (!_pressed && _press.WasPressedThisFrame() && Hub.ThrowsLocked) Debug.Log($"[DISX] Press while throws locked ({Hub.LockReason})");
            if (!_pressed && _press.WasPressedThisFrame() && TryGetAimRay(out var menuRay) && DiscGolf.Course.HoleMenu.PressByRay(menuRay)) return;

            if (Hub.ThrowsLocked && !_pressed)
            {
                // One throw at a time: wait until the player is at the lie.
                ShowVisuals(false);
                Power = 0f;
                return;
            }
            ShowVisuals(true);

            if (!TryGetAimRay(out var ray)) return;
            Vector2 angles = Angles(ray.direction);

            if (!_pressed)
            {
                AimPoint = FindLanding(ray);
                Power = 0f;
                Curve = 0f;
                // WasPressedThisFrame too: an emulator tap can press and release between two frames.
                if (PressHeld || _press.WasPressedThisFrame())
                {
                    _pressed = true;
                    _dragged = false;
                    _pressTime = Time.time;
                    _pressAngles = angles;
                    _lockedAim = AimPoint;
                    _gazeCharge = AimSource == "head gaze";
                    Hint = "";
                }
            }
            else
            {
                float pull = _pressAngles.y - angles.y;              // looking/pointing down = pulling back
                float side = Mathf.DeltaAngle(_pressAngles.x, angles.x);
                if (Mathf.Abs(pull) > 1f || Mathf.Abs(side) > 1f) _dragged = true;

                if (_gazeCharge && !_dragged)
                {
                    // Head gaze only: hold to charge, ping-pong so a late release isn't stuck at full.
                    Power = Mathf.PingPong((Time.time - _pressTime) / ChargeSeconds, 1f);
                }
                else
                {
                    // Slingshot: drag length is power, the sideways part is curve. Dragging up
                    // (away from the player) adds nothing, so a sideways drag still throws.
                    float back = Mathf.Max(pull, 0f);
                    Power = Mathf.Clamp01(Mathf.Sqrt(back * back + side * side) / FullPowerDragDegrees);
                    Curve = Mathf.Clamp(side / FullCurveDragDegrees, -1f, 1f);
                }

                if (!PressHeld)
                {
                    _pressed = false;
                    if (Time.time - _pressTime < TapSeconds && Power < 0.2f)
                    {
                        // A quick pinch or click with no drag: throw to where you point, with the
                        // power that distance needs. The forgiving way to play with a pointer
                        // (the PICO emulator, a hand ray), where a drag is hard to judge.
                        Power = PowerFor(Vector3.ProjectOnPlane(_lockedAim - ReleasePoint, Vector3.up).magnitude);
                        Curve = 0f;
                        Debug.Log($"[DISX] Caddie tap throw: {Power:0.00} power to the aimed spot");
                        Throw();
                    }
                    else if (Power > 0.05f) Throw();
                    else Hint = "No throw: drag further before letting go, or tap to throw to where you point";
                }
            }

            UpdateVisuals();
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

        Vector3 FindLanding(Ray ray)
        {
            if (Physics.Raycast(ray, out var hit, 250f, AimMask, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<DiscFlight>() == null)
                return hit.point;
            // Aiming at the sky or off the island: project onto the floor plane at a capped distance.
            Vector3 flat = Vector3.ProjectOnPlane(ray.direction, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Rig.BodyForward;
            if (ray.direction.y < -0.01f)
            {
                float t = -ray.origin.y / ray.direction.y;
                if (t > 0f && t < 250f) return ray.origin + ray.direction * t;
            }
            return new Vector3(ray.origin.x, 0f, ray.origin.z) + flat.normalized * 60f;
        }

        Vector3 ReleasePoint =>
            Rig.HeadPosition + Rig.BodyForward * 0.35f + Vector3.down * 0.35f +
            Rig.BodyRight * (RightHanded ? 0.15f : -0.15f);

        /// <summary>Caddie power that carries a throw about <paramref name="dist"/> metres (from the round sim fit).</summary>
        float PowerFor(float dist)
        {
            float toBasket = Hub.AimTarget != null ? Vector3.ProjectOnPlane(Hub.AimTarget.position - ReleasePoint, Vector3.up).magnitude : dist;
            if (toBasket < AutoPuttDistance)
                return Mathf.Clamp01((Mathf.Lerp(4.2f, 9.5f, dist / 9f) - 3f) / 12f);
            float speed = Mathf.Clamp(6f + dist * 0.30f, MinSpeed, MaxSpeed);
            return Mathf.Pow(Mathf.Clamp01((speed - MinSpeed) / (MaxSpeed - MinSpeed)), 1f / 0.8f);
        }

        void Throw()
        {
            Vector3 from = ReleasePoint;
            Vector3 flat = Vector3.ProjectOnPlane(_lockedAim - from, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Rig.BodyForward;
            // Putt by where the player stands, not where they aim: a short aim on a long hole is a
            // weak drive, not a putt.
            float basketDistance = Hub.AimTarget != null
                ? Vector3.ProjectOnPlane(Hub.AimTarget.position - from, Vector3.up).magnitude
                : flat.magnitude;
            var type = basketDistance < AutoPuttDistance ? ThrowType.Putt : SelectedType;

            float speed = Mathf.Lerp(MinSpeed, MaxSpeed, Mathf.Pow(Power, 0.8f));
            if (type == ThrowType.Putt) speed = Mathf.Lerp(3f, 15f, Power);   // 3 m putts want ~7 m/s, 9 m ~13
            float loft = LoftDegrees;
            if (type == ThrowType.Putt && Hub.AimTarget != null)
            {
                // Putts are thrown at the chains, not lofted: aim at chain height plus a small arc
                // that grows with distance, so a tap-in from 1 m goes straight in.
                float chainsY = Hub.AimTarget.position.y + 1.05f;
                float toChains = Mathf.Atan2(chainsY - from.y, Mathf.Max(basketDistance, 0.3f)) * Mathf.Rad2Deg;
                loft = toChains + Mathf.Clamp(basketDistance * 0.9f, 0f, LoftDegrees);
            }
            Vector3 dir = Quaternion.AngleAxis(-loft, Vector3.Cross(Vector3.up, flat.normalized)) * flat.normalized;
            Vector3 v = dir * speed;
            float spin = ThrowMath.SpinRps(speed, type, RightHanded);

            var disc = Hub.Bag != null ? Hub.Bag.SpawnSelected(from, Quaternion.identity) : null;
            Hub.ReturnLieDiscToBag();
            if (disc == null) return;
            Hub.Submit(new ThrowRelease
            {
                Position = from,
                RawVelocity = v,
                Velocity = v,
                SpinRps = spin,
                HyzerDegrees = Curve * MaxHyzerDegrees,
                NoseDegrees = -1f,
                Type = type,
                Source = ThrowInputMode.Caddie,
            }, disc);
        }

        void UpdateVisuals()
        {
            Vector3 target = _pressed ? _lockedAim : AimPoint;
            if (Reticle != null)
            {
                Reticle.position = target + Vector3.up * 0.02f;
                float s = 0.6f + Power * 1.2f;
                Reticle.localScale = new Vector3(s, 0.01f, s);
                if (ReticleRenderer != null)
                {
                    ReticleRenderer.GetPropertyBlock(_mpb);
                    _mpb.SetColor("_BaseColor", Color.Lerp(new Color(1f, 1f, 1f, 0.8f), new Color(1f, 0.35f, 0.2f, 0.9f), Power));
                    ReticleRenderer.SetPropertyBlock(_mpb);
                }
            }
            if (AimLine != null)
            {
                Vector3 from = ReleasePoint;
                const int n = 24;
                AimLine.positionCount = n;
                Vector3 side = Vector3.Cross(Vector3.up, (target - from).normalized);
                float arc = Mathf.Clamp(Vector3.Distance(from, target) * 0.12f, 0.3f, 6f);
                for (int i = 0; i < n; i++)
                {
                    float t = i / (n - 1f);
                    Vector3 p = Vector3.Lerp(from, target, t);
                    p += Vector3.up * (4f * arc * t * (1f - t));
                    p += side * (-Curve * arc * 0.8f * 4f * t * (1f - t) * ThrowMath.SpinSign(SelectedType, RightHanded));
                    AimLine.SetPosition(i, p);
                }
            }
        }

        public override string Status =>
            $"aim by {AimSource}, {SelectedType}, disc {(Hub != null && Hub.Bag != null ? Hub.Bag.Selected.Name : "-")}" +
            (Hub != null && Hub.ThrowsLocked && !_pressed ? $", waiting: {Hub.LockReason}" :
             _pressed ? $", power {Power * 100f:0}% curve {Curve:+0.00;-0.00}"
                      : (Hint.Length > 0 ? ", " + Hint : ", press, drag back (and sideways to curve), let go"));
    }
}
