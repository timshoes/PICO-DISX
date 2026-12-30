using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace DiscGolf.Core
{
    /// <summary>
    /// One place to find the head, the tracking space and whether an XR runtime is actually running.
    /// Hand joints and controller poses arrive in tracking (session) space; convert them with
    /// <see cref="ToWorld(Pose)"/>.
    /// </summary>
    public class XRRig : MonoBehaviour
    {
        public static XRRig Instance { get; private set; }

        public XROrigin Origin;
        public Camera Head;

        static readonly List<XRDisplaySubsystem> s_Displays = new List<XRDisplaySubsystem>();

        public Transform TrackingSpace => Origin != null && Origin.CameraFloorOffsetObject != null
            ? Origin.CameraFloorOffsetObject.transform
            : transform;

        void Awake()
        {
            Instance = this;
            if (Origin == null) Origin = GetComponentInChildren<XROrigin>();
            if (Head == null) Head = Origin != null ? Origin.Camera : Camera.main;
        }

        /// <summary>True when an XR display is running (headset or emulator), false in the Editor without XR.</summary>
        public static bool XRActive
        {
            get
            {
                SubsystemManager.GetSubsystems(s_Displays);
                foreach (var d in s_Displays) if (d.running) return true;
                return false;
            }
        }

        public static string ActiveLoaderName
        {
            get
            {
                var manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
                return manager != null && manager.activeLoader != null ? manager.activeLoader.name : "none";
            }
        }

        /// <summary>
        /// True in the PICO Emulator (an x86_64 Android image, e.g. "Pico swan_oversea_x86_64").
        /// Headsets are ARM, so this never fires on hardware.
        /// </summary>
        public static bool IsEmulator =>
            Application.platform == RuntimePlatform.Android &&
            (SystemInfo.deviceModel.Contains("x86") || SystemInfo.processorType.Contains("x86") ||
             SystemInfo.processorType.Contains("Intel") || SystemInfo.processorType.Contains("AMD"));

        public Pose ToWorld(Pose trackingPose)
        {
            var t = TrackingSpace;
            return new Pose(t.TransformPoint(trackingPose.position), t.rotation * trackingPose.rotation);
        }

        public Vector3 HeadPosition => Head != null ? Head.transform.position : Vector3.up * 1.6f;

        /// <summary>Head forward flattened onto the floor: the direction the player's body faces.</summary>
        public Vector3 BodyForward
        {
            get
            {
                if (Head == null) return Vector3.forward;
                Vector3 f = Vector3.ProjectOnPlane(Head.transform.forward, Vector3.up);
                if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(Head.transform.up, Vector3.up);
                return f.normalized;
            }
        }

        public Vector3 BodyRight => Vector3.Cross(Vector3.up, BodyForward);
    }
}
