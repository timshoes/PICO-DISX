using System.Collections;
using System.Collections.Generic;
using DiscGolf.Core;
using DiscGolf.Platform;
using DiscGolf.Throwing;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;

namespace DiscGolf.Course
{
    /// <summary>
    /// The first minute: find the player's room, let them turn toward where they want to play and
    /// pinch (or pull a trigger), then dissolve the walls, floor and ceiling across 200 degrees in
    /// that direction to reveal the landscape. Furniture and the wall behind stay.
    /// </summary>
    public class ArrivalFlow : MonoBehaviour
    {
        public RoomScanner Scanner;
        public RoomPortal Portal;
        public HoleFlow Hole;
        [Tooltip("The landscape and course: hidden until the player has chosen a direction.")]
        public GameObject CourseRoot;
        [Tooltip("Sky dome and other far scenery: hidden until then too.")]
        public GameObject Sky;
        public TextMesh Prompt;
        [Tooltip("Builds the landscape while the room is found; the room opens only once it is ready.")]
        public DiscGolf.World.WorldGenerator World;

        [Header("Feel")]
        public float RevealHalfAngle = 100f;
        public float RevealSeconds = 4.5f;
        public float PinchClosed = 0.02f;

        public enum Stage { FindingRoom, ChoosingDirection, Revealing, Playing }
        public Stage Current { get; private set; } = Stage.FindingRoom;

        Vector3 _dir = Vector3.forward;
        InputAction _confirm;
        bool _pinchWasClosed = true;
        static readonly List<XRHandSubsystem> s_Hands = new List<XRHandSubsystem>();

        void Awake()
        {
            if (Hole != null) Hole.WaitForArrival = true;
            if (CourseRoot != null) CourseRoot.SetActive(false);
            AudioListener.volume = 0f;  // the outdoors arrives as sound first, when the room opens
            if (Sky != null) Sky.SetActive(false);
        }

        void OnEnable()
        {
            _confirm = new InputAction("ConfirmDirection", InputActionType.Button);
            _confirm.AddBinding("<XRController>/triggerPressed");
            _confirm.AddBinding("<XRController>/primaryButton");
            // Hand-interaction pinch (the PICO emulator's eye-hand mode, and system hand rays).
            _confirm.AddBinding("<HandInteraction>{RightHand}/pinchTouched");
            _confirm.AddBinding("<HandInteraction>{LeftHand}/pinchTouched");
            _confirm.AddBinding("<Keyboard>/space");
            _confirm.AddBinding("<Keyboard>/enter");
            _confirm.AddBinding("<Mouse>/leftButton");
            _confirm.Enable();
            if (Scanner != null) Scanner.Ready += OnRoomReady;
        }

        void OnDisable()
        {
            _confirm?.Dispose();
            if (Scanner != null) Scanner.Ready -= OnRoomReady;
        }

        void Start()
        {
            if (ThrowInput.Instance != null) ThrowInput.Instance.LockThrows("arriving");
            Say("Finding your room...");
        }

        void OnRoomReady(RoomModel room)
        {
            var rig = XRRig.Instance;
            Vector3 origin = rig != null ? rig.HeadPosition : Vector3.zero;
            if (Portal != null)
            {
                Portal.Build(room, origin);
                Portal.SetReveal(0f);
                Portal.SetGlow(1f);
            }
            if (Sky != null) Sky.SetActive(true);
            _dir = rig != null ? rig.BodyForward : Vector3.forward;
            Current = Stage.ChoosingDirection;
            _pinchWasClosed = true;
            Say("Turn toward where you'd like to play,\nthen pinch or pull a trigger");
            Debug.Log("[DISX] Arrival: room ready, choose a direction");
            // Automated performance runs (development builds, with a disx_autoplay file put there by adb):
            // go straight into the valley, nobody needs to pinch. disx_autoplay also starts the turning
            // tour (PerfMonitor), so it is for unattended runs only; the frame-time test (disx_bisect)
            // opens the valley without turning the player.
            string files = Application.persistentDataPath;
            if (Debug.isDebugBuild && (System.IO.File.Exists(System.IO.Path.Combine(files, "disx_autoplay"))
                                       || System.IO.File.Exists(System.IO.Path.Combine(files, "disx_bisect"))))
                StartCoroutine(Reveal());
        }

        void Update()
        {
            var rig = XRRig.Instance;
            if (Current == Stage.ChoosingDirection && rig != null)
            {
                // The glow follows where the player faces, smoothed so it doesn't jitter.
                _dir = Vector3.Slerp(_dir, rig.BodyForward, 1f - Mathf.Exp(-Time.deltaTime * 6f));
                if (Portal != null) { Portal.SetDirection(_dir); Portal.SetOrigin(rig.HeadPosition); }
                if (Confirmed()) StartCoroutine(Reveal());
            }
            if (Prompt != null && Prompt.gameObject.activeSelf && rig != null && rig.Head != null)
            {
                Vector3 target = rig.HeadPosition + rig.BodyForward * 1.3f + Vector3.down * 0.15f;
                Prompt.transform.position = Vector3.Lerp(Prompt.transform.position, target, 1f - Mathf.Exp(-Time.deltaTime * 4f));
                Prompt.transform.rotation = Quaternion.LookRotation(Prompt.transform.position - rig.HeadPosition, Vector3.up);
            }
        }

        bool Confirmed()
        {
            if (_confirm.WasPressedThisFrame()) return true;
            bool closed = false;
            SubsystemManager.GetSubsystems(s_Hands);
            foreach (var s in s_Hands)
            {
                if (!s.running) continue;
                closed |= Pinching(s.leftHand) || Pinching(s.rightHand);
            }
            bool pressed = closed && !_pinchWasClosed;
            _pinchWasClosed = closed;
            return pressed;
        }

        bool Pinching(XRHand hand)
        {
            if (!hand.isTracked) return false;
            if (!hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var t)) return false;
            if (!hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var i)) return false;
            return Vector3.Distance(t.position, i.position) < PinchClosed;
        }

        IEnumerator Reveal()
        {
            Current = Stage.Revealing;
            if (World != null && !World.IsReady)
            {
                while (!World.IsReady) { Say("Preparing your valley... " + Mathf.RoundToInt(World.Progress * 100f) + "%"); yield return null; }
            }
            var rig = XRRig.Instance;
            Vector3 dir = _dir; dir.y = 0f; dir.Normalize();
            Debug.Log($"[DISX] Arrival: playing toward {dir}, opening the room");
            Say(null);
            HoleFlow.PlayForward = dir;
            if (Portal != null) { Portal.SetDirection(dir); if (rig != null) Portal.SetOrigin(rig.HeadPosition); }
            if (CourseRoot != null) CourseRoot.SetActive(true);
            if (Hole != null) Hole.Restart();
            if (ThrowInput.Instance != null) ThrowInput.Instance.LockThrows("arriving");

            // Sound first: the valley is heard through the walls before they open.
            for (float a = 0f; a < 1.6f; a += Time.deltaTime)
            {
                AudioListener.volume = Mathf.SmoothStep(0f, 0.75f, a / 1.6f);
                yield return null;
            }
            float t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(RevealSeconds, 0.01f));
                float e = t * t * (3f - 2f * t);
                if (Portal != null) { Portal.SetReveal(e * RevealHalfAngle); Portal.SetGlow(1f - t); }
                AudioListener.volume = Mathf.Lerp(0.75f, 1f, t);
                yield return null;
            }
            Current = Stage.Playing;
            if (ThrowInput.Instance != null) ThrowInput.Instance.UnlockThrows();
            Debug.Log("[DISX] Arrival: room open, play");
        }

        void Say(string text)
        {
            if (Prompt == null) return;
            Prompt.gameObject.SetActive(!string.IsNullOrEmpty(text));
            if (!string.IsNullOrEmpty(text)) Prompt.text = text;
        }
    }
}
