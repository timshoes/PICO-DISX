using UnityEngine;
using UnityEngine.InputSystem;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Controller throwing: hold grip near the bag to take a disc, swing, let go of grip to release.
    /// Uses generic XRController bindings so PICO, Quest and the emulator's controller mode all work.
    /// Also exposes the controller's aim ray and trigger for Caddie mode.
    /// </summary>
    public class ControllerThrowSource : TrackedThrowSource
    {
        public override ThrowInputMode Mode => ThrowInputMode.Controller;

        InputAction _position, _rotation, _tracked, _grip, _velocity, _aimPosition, _aimRotation, _trigger;
        string _hand;

        void OnEnable() => BuildActions();

        void OnDisable() => DisposeActions();

        void BuildActions()
        {
            DisposeActions();
            _hand = RightHanded ? "{RightHand}" : "{LeftHand}";
            _position = Make("<XRController>" + _hand + "/devicePosition");
            _rotation = Make("<XRController>" + _hand + "/deviceRotation");
            _tracked = Make("<XRController>" + _hand + "/isTracked", InputActionType.Button);
            _grip = Make("<XRController>" + _hand + "/grip");
            // Sits inside the grip pose on every OpenXR controller; simply absent where it isn't offered.
            _velocity = Make("<XRController>" + _hand + "/devicePose/velocity");
            _aimPosition = Make("<XRController>" + _hand + "/pointerPosition");
            _aimRotation = Make("<XRController>" + _hand + "/pointerRotation");
            _trigger = Make("<XRController>" + _hand + "/trigger");
        }

        static InputAction Make(string binding, InputActionType type = InputActionType.Value)
        {
            var a = new InputAction(binding: binding, type: type);
            a.Enable();
            return a;
        }

        void DisposeActions()
        {
            foreach (var a in new[] { _position, _rotation, _tracked, _grip, _velocity, _aimPosition, _aimRotation, _trigger })
                a?.Dispose();
        }

        protected override void Update()
        {
            if (Hub != null && _hand != (Hub.RightHanded ? "{RightHand}" : "{LeftHand}")) BuildActions();
            base.Update();
        }

        /// <summary>Any XRController-shaped device is tracked, including OpenXR hand-interaction
        /// devices (which is what the PICO Emulator's eye-hand mode sends).</summary>
        public bool AnyTracked =>
            _tracked != null && _position != null && _position.activeControl != null &&
            (_tracked.activeControl == null || _tracked.IsPressed());

        /// <summary>A real controller is tracked (not a hand posing as an XRController).</summary>
        public bool ControllerTracked => AnyTracked && !IsHandDevice(_position.activeControl.device);

        static bool IsHandDevice(InputDevice device) =>
            device != null && device.layout.IndexOf("Hand", System.StringComparison.OrdinalIgnoreCase) >= 0;

        public override bool IsAvailable => ControllerTracked;

        public float Trigger => _trigger != null ? _trigger.ReadValue<float>() : 0f;

        /// <summary>Name of the device giving the aim ray, for the panel.</summary>
        public string AimDeviceName => AnyTracked ? _position.activeControl.device.name : "-";

        public bool TryGetAimRay(out Ray ray)
        {
            ray = default;
            if (!AnyTracked || Rig == null) return false;
            var pos = _aimPosition.activeControl != null ? _aimPosition.ReadValue<Vector3>() : _position.ReadValue<Vector3>();
            var rot = _aimRotation.activeControl != null ? _aimRotation.ReadValue<Quaternion>() : _rotation.ReadValue<Quaternion>();
            var world = Rig.ToWorld(new Pose(pos, rot));
            ray = new Ray(world.position, world.rotation * Vector3.forward);
            return true;
        }

        protected override bool TryGetPalm(out Pose palm, out Vector3 palmNormal)
        {
            palm = default;
            palmNormal = Vector3.down;
            if (!ControllerTracked || Rig == null) return false;
            Vector3 at = _position.ReadValue<Vector3>();
            // Out of the cameras' sight the headset carries on for a moment from the controller's own
            // motion sensors, and is still right: believe it briefly, as long as the position moves.
            bool seen = _tracked.controls.Count == 0 || _tracked.ReadValue<float>() > 0.5f;
            _unseen = seen ? 0f : _unseen + Time.deltaTime;
            bool frozen = !seen && (at - _lastAt).sqrMagnitude < 1e-10f;
            _lastAt = at;
            if (_unseen > UnseenSeconds || frozen) return false;
            palm = Rig.ToWorld(new Pose(at, _rotation.ReadValue<Quaternion>()));
            // A right hand holding a controller has its palm facing left (toward the body centre).
            palmNormal = palm.rotation * (RightHanded ? Vector3.left : Vector3.right);
            return true;
        }

        [Header("How the disc lies in the fist")]
        [Tooltip("A controller's handle leans forward in a relaxed fist; the disc is level when it leans by this much (degrees). ESTIMATED.")]
        public float HandleLean = 30f;
        [Tooltip("A relaxed hand rolls its palm slightly down; the disc is level at this roll (degrees). ESTIMATED.")]
        public float RelaxedRoll = 10f;

        [Tooltip("How long the controller's position is believed after the cameras lose it (s).")]
        public float UnseenSeconds = 0.12f;

        float _unseen;
        Vector3 _lastAt;
        bool _forehand;
        float _style;            // 0 = backhand grip, 1 = forehand grip (blends when it changes)
        int _styleFrame = -1;

        protected override bool GripTrusted => _grip != null && _grip.controls.Count > 0;
        protected override bool IsForehand(ReleaseJudge.Decision d) => _forehand;

        protected override bool TryGetDeviceVelocity(out Vector3 velocity)
        {
            velocity = default;
            if (_velocity == null || _velocity.controls.Count == 0 || Rig == null || Rig.TrackingSpace == null) return false;
            velocity = Rig.TrackingSpace.rotation * _velocity.ReadValue<Vector3>();
            return velocity.sqrMagnitude > 1e-8f;
        }

        /// <summary>
        /// The disc is fixed in the fist and moves with it one to one, so the tilt you see is the tilt
        /// that flies. Backhand (palm facing in): thumb on top, so the disc's top faces along the
        /// handle toward the thumb. Turn the palm up and it becomes a forehand grip: the disc lies on
        /// the fingers, its top facing out of the palm. The change happens only while the hand is slow.
        /// OpenXR grip pose, in Unity's axes: +Z runs up the handle from little finger to thumb, and
        /// -Y points away from the wrist, along the forearm.
        /// </summary>
        protected override Pose HoldPose(Pose palm, Vector3 palmNormal)
        {
            Vector3 handle = palm.rotation * Vector3.forward, back = palm.rotation * Vector3.up;
            float lean = HandleLean * Mathf.Deg2Rad, roll = RelaxedRoll * Mathf.Deg2Rad;
            Vector3 thumbUp = Mathf.Cos(lean) * handle + Mathf.Sin(lean) * back;
            Vector3 reach = Mathf.Sin(lean) * handle - Mathf.Cos(lean) * back;

            if (_styleFrame != Time.frameCount)
            {
                _styleFrame = Time.frameCount;
                float up = palmNormal.y;
                bool slow = Judge.Track.Count < 4 || !Judge.Track.TryMotion(Judge.Track.Last.T, Judge.FitHalf, out var m) || m.Velocity.magnitude < 2f;
                if (slow) _forehand = _forehand ? up > 0.35f : up > 0.65f;
                _style = Mathf.MoveTowards(_style, _forehand ? 1f : 0f, Time.deltaTime * 6f);
            }
            Vector3 upBack = Mathf.Cos(roll) * thumbUp - Mathf.Sin(roll) * palmNormal;
            Vector3 upFore = Mathf.Cos(20f * Mathf.Deg2Rad) * palmNormal + Mathf.Sin(20f * Mathf.Deg2Rad) * thumbUp;
            Vector3 discUp = Vector3.Slerp(upBack, upFore, _style).normalized;
            Vector3 centre = Vector3.Lerp(palmNormal * 0.06f + reach * 0.07f, reach * 0.12f + palmNormal * 0.02f, _style);
            Vector3 fwd = Vector3.ProjectOnPlane(reach, discUp);
            return new Pose(palm.position + centre, Quaternion.LookRotation(fwd.sqrMagnitude > 1e-4f ? fwd : handle, discUp));
        }

        protected override float ReadGrip() => _grip != null ? _grip.ReadValue<float>() : 0f;

        public override string Status =>
            ControllerTracked
                ? $"{(RightHanded ? "right" : "left")} controller {PoseStatus} trigger {Trigger:0.00} ({_position.activeControl?.device.name})"
                : "no tracked controller";
    }
}
