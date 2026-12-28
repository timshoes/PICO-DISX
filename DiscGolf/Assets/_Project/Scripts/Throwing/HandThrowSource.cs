using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Bare-hand throwing from XR Hands joint data (works on PICO and Quest through OpenXR's
    /// XR_EXT_hand_tracking). Grip = a thumb-and-index pinch, the way a disc is held by the rim;
    /// release = opening the pinch. The disc is held flat (parallel to the ground with the palm
    /// facing in), rim between thumb and fingers. Also exposes the pinch for Caddie mode and
    /// per-hand stats for the diagnostics panel.
    /// </summary>
    public class HandThrowSource : TrackedThrowSource
    {
        public override ThrowInputMode Mode => ThrowInputMode.Hands;

        [Tooltip("Thumb-to-index tip distance (m) that counts as a pinch.")]
        public float PinchDistance = 0.025f;
        [Tooltip("Thumb-to-index distance (m) for a fully closed (1) and fully open (0) grip.")]
        public float PinchClosed = 0.015f;
        public float PinchOpen = 0.06f;
        [Tooltip("Roll from the palm to the disc, degrees (90 = disc flat when the palm faces in). Mirrored for the left hand.")]
        public float HoldRollDegrees = 90f;
        [Tooltip("How far the disc centre sits from the pinch, out of the palm (m). A disc is 21 cm across.")]
        public float HoldReach = 0.09f;
        [Tooltip("How far the disc centre sits from the pinch toward the fingertips (m).")]
        public float HoldForward = 0.02f;

        Vector3 _cachedPinch;
        Quaternion _smoothRot = Quaternion.identity;
        float _smoothTime = -1f;
        int _smoothFrame = -1;
        float _cachedPinchDistance = 1f;

        static readonly List<XRHandSubsystem> s_Subsystems = new List<XRHandSubsystem>();
        XRHandSubsystem _subsystem;
        int _cachedFrame = -1;
        bool _cachedTracked;
        Pose _cachedPalm;
        Vector3 _cachedNormal;
        float _cachedCurl;

        public XRHandSubsystem Subsystem => FindSubsystem();
        public float Curl { get { Refresh(); return _cachedCurl; } }
        public bool IsPinching { get; private set; }
        public Pose PalmWorld { get { Refresh(); return _cachedPalm; } }

        public override bool IsAvailable { get { Refresh(); return _cachedTracked; } }

        public override string Status
        {
            get
            {
                var s = FindSubsystem();
                if (s == null) return "no XRHandSubsystem";
                if (!s.running) return "XRHandSubsystem not running";
                return $"{(RightHanded ? "right" : "left")} hand {PoseStatus} curl {Curl:0.00} pinch {(IsPinching ? "yes" : "no")}";
            }
        }

        XRHandSubsystem FindSubsystem()
        {
            if (_subsystem != null && _subsystem.running) return _subsystem;
            SubsystemManager.GetSubsystems(s_Subsystems);
            _subsystem = null;
            foreach (var s in s_Subsystems) { _subsystem = s; if (s.running) break; }
            return _subsystem;
        }

        public XRHand ThrowingHand
        {
            get
            {
                var s = FindSubsystem();
                return s == null ? default : (RightHanded ? s.rightHand : s.leftHand);
            }
        }

        void Refresh()
        {
            if (_cachedFrame == Time.frameCount) return;
            _cachedFrame = Time.frameCount;
            _cachedTracked = false;
            IsPinching = false;

            var s = FindSubsystem();
            if (s == null || !s.running || Rig == null) return;
            var hand = RightHanded ? s.rightHand : s.leftHand;
            if (!hand.isTracked) return;
            if (!hand.GetJoint(XRHandJointID.Palm).TryGetPose(out var palm)) return;

            _cachedPalm = Rig.ToWorld(palm);
            // OpenXR palm joint: +Y points out of the back of the hand, so the palm faces -Y.
            _cachedNormal = _cachedPalm.rotation * Vector3.down;
            _cachedCurl = FingerCurl(hand);
            _cachedPinchDistance = 1f;
            _cachedPinch = _cachedPalm.position;
            if (hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var thumb) &&
                hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var index))
            {
                _cachedPinchDistance = Vector3.Distance(thumb.position, index.position);
                _cachedPinch = Rig.ToWorld(new Pose((thumb.position + index.position) * 0.5f, Quaternion.identity)).position;
                IsPinching = _cachedPinchDistance < PinchDistance;
            }
            _cachedTracked = true;
        }

        /// <summary>0 = thumb and index apart, 1 = touching.</summary>
        public float PinchAmount { get { Refresh(); return 1f - Mathf.Clamp01((_cachedPinchDistance - PinchClosed) / Mathf.Max(PinchOpen - PinchClosed, 1e-3f)); } }

        protected override Vector3 GrabPoint(Pose palm) { Refresh(); return _cachedPinch; }

        protected override Pose HoldPose(Pose palm, Vector3 palmNormal)
        {
            Refresh();
            float roll = RightHanded ? HoldRollDegrees : -HoldRollDegrees;
            Quaternion rot = palm.rotation * Quaternion.Euler(0f, 0f, roll);
            Vector3 fingers = palm.rotation * Vector3.forward;
            Vector3 centre = _cachedPinch + palmNormal * HoldReach + fingers * HoldForward;
            // Hand tracking jitters: smooth the disc's tilt a little so it sits steady in the hand.
            if (_smoothFrame != Time.frameCount)
            {
                _smoothFrame = Time.frameCount;
                _smoothRot = Time.time - _smoothTime > 0.2f ? rot : Quaternion.Slerp(_smoothRot, rot, 1f - Mathf.Exp(-Time.deltaTime * 22f));
                _smoothTime = Time.time;
            }
            return new Pose(centre, _smoothRot);
        }

        protected override bool TryGetPalm(out Pose palm, out Vector3 palmNormal)
        {
            Refresh();
            palm = _cachedPalm;
            palmNormal = _cachedNormal;
            return _cachedTracked;
        }

        protected override float ReadGrip() => PinchAmount;

        /// <summary>Average bend of index..little fingers, 0 = straight, 1 = fist.</summary>
        static float FingerCurl(XRHand hand)
        {
            float total = 0f;
            int counted = 0;
            total += Bend(hand, XRHandJointID.IndexMetacarpal, XRHandJointID.IndexProximal, XRHandJointID.IndexIntermediate, XRHandJointID.IndexTip, ref counted);
            total += Bend(hand, XRHandJointID.MiddleMetacarpal, XRHandJointID.MiddleProximal, XRHandJointID.MiddleIntermediate, XRHandJointID.MiddleTip, ref counted);
            total += Bend(hand, XRHandJointID.RingMetacarpal, XRHandJointID.RingProximal, XRHandJointID.RingIntermediate, XRHandJointID.RingTip, ref counted);
            total += Bend(hand, XRHandJointID.LittleMetacarpal, XRHandJointID.LittleProximal, XRHandJointID.LittleIntermediate, XRHandJointID.LittleTip, ref counted);
            return counted == 0 ? 0f : total / counted;
        }

        static float Bend(XRHand hand, XRHandJointID meta, XRHandJointID prox, XRHandJointID inter, XRHandJointID tip, ref int counted)
        {
            if (!hand.GetJoint(meta).TryGetPose(out var m) || !hand.GetJoint(prox).TryGetPose(out var p) ||
                !hand.GetJoint(inter).TryGetPose(out var i) || !hand.GetJoint(tip).TryGetPose(out var t))
                return 0f;
            float a1 = Vector3.Angle(p.position - m.position, i.position - p.position);
            float a2 = Vector3.Angle(i.position - p.position, t.position - i.position);
            counted++;
            // Straight finger ~0-20 degrees total, full fist ~180+.
            return Mathf.Clamp01((a1 + a2 - 25f) / 150f);
        }

        /// <summary>Count of joints with a valid pose, for the emulator test.</summary>
        public static int ValidJointCount(XRHand hand)
        {
            if (!hand.isTracked) return 0;
            int n = 0;
            for (var id = XRHandJointID.BeginMarker; id < XRHandJointID.EndMarker; id++)
                if (hand.GetJoint(id).TryGetPose(out _)) n++;
            return n;
        }
    }
}
