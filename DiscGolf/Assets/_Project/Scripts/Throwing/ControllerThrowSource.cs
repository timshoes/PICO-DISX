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

        InputAction _position, _rotation, _tracked, _grip, _aimPosition, _aimRotation, _trigger;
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
            foreach (var a in new[] { _position, _rotation, _tracked, _grip, _aimPosition, _aimRotation, _trigger })
                a?.Dispose();
        }

        protected override void Update()
        {
            if (Hub != null && _hand != (Hub.RightHanded ? "{RightHand}" : "{LeftHand}")) BuildActions();
            bool had = IsBusy;
            base.Update();
            // A small tick in the hand as the disc is taken from the bag.
            if (!had && IsBusy && IsActiveSource) DiscGolf.World.WorldAudio.Rumble(0f, 0.18f, 0.03f);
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
            palm = Rig.ToWorld(new Pose(_position.ReadValue<Vector3>(), _rotation.ReadValue<Quaternion>()));
            // A right hand holding a controller has its palm facing left (toward the body centre).
            palmNormal = palm.rotation * (RightHanded ? Vector3.left : Vector3.right);
            return true;
        }

        /// <summary>
        /// The disc sits flat in front of the fist, the way it is held by the rim: it points where the
        /// controller points (left and right), and tilts with the wrist's roll (hyzer or anhyzer), but
        /// not with the controller's own upward tilt, which made it stand on edge.
        /// </summary>
        protected override Pose HoldPose(Pose palm, Vector3 palmNormal)
        {
            Vector3 f = palm.rotation * Vector3.forward;
            Vector3 flat = Vector3.ProjectOnPlane(f, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Rig != null ? Rig.BodyForward : Vector3.forward;
            flat.Normalize();
            Vector3 cu = palm.rotation * Vector3.up;
            Vector3 upInPlane = Vector3.ProjectOnPlane(cu, flat);
            float roll = upInPlane.sqrMagnitude > 1e-4f ? Vector3.SignedAngle(Vector3.up, upInPlane, flat) : 0f;
            roll = Mathf.Clamp(roll, -70f, 70f);
            Quaternion rot = Quaternion.LookRotation(flat, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
            Vector3 pos = palm.position + rot * new Vector3(0f, -0.01f, 0.1f);
            return new Pose(pos, rot);
        }

        protected override float ReadGrip() => _grip != null ? _grip.ReadValue<float>() : 0f;

        public override string Status =>
            ControllerTracked
                ? $"{(RightHanded ? "right" : "left")} controller {PoseStatus} trigger {Trigger:0.00} ({_position.activeControl?.device.name})"
                : "no tracked controller";
    }
}
