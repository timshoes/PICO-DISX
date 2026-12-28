using System.Collections.Generic;
using DiscGolf.Throwing;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace DiscGolf.Core
{
    /// <summary>
    /// Shows both tracked hands as see-through hands with a bright outline (like the headsets' own
    /// hands). The hand meshes come from Unity's XR Hands sample and are posed by XRHandSkeletonDriver
    /// from OpenXR hand tracking, so the same hands work on PICO and Quest. The throwing hand turns
    /// yellow while a pinch is closed on nothing yet (selecting), and goes back to white once a disc is
    /// held. While a hand is tracked, the controller block for that hand is hidden.
    /// </summary>
    public class HandOutline : MonoBehaviour
    {
        public Material HandMaterial;
        [Tooltip("Used while the throwing hand is pinching to pick a disc.")]
        public Material SelectMaterial;
        public GameObject LeftHandRoot;
        public GameObject RightHandRoot;
        public GameObject LeftMarker;
        public GameObject RightMarker;
        public HandThrowSource Hands;

        Renderer[] _left, _right;
        static readonly List<XRHandSubsystem> s_Subsystems = new List<XRHandSubsystem>();

        void Start()
        {
            _left = Prepare(LeftHandRoot);
            _right = Prepare(RightHandRoot);
        }

        Renderer[] Prepare(GameObject root)
        {
            if (root == null) return new Renderer[0];
            var rs = root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in rs)
            {
                r.sharedMaterial = HandMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return rs;
        }

        XRHandSubsystem Subsystem()
        {
            SubsystemManager.GetSubsystems(s_Subsystems);
            foreach (var s in s_Subsystems) if (s.running) return s;
            return null;
        }

        void LateUpdate()
        {
            var s = Subsystem();
            bool leftOn = s != null && s.leftHand.isTracked;
            bool rightOn = s != null && s.rightHand.isTracked;
            Show(_left, leftOn, MaterialFor(false));
            Show(_right, rightOn, MaterialFor(true));
            if (LeftMarker != null) LeftMarker.SetActive(!leftOn);
            if (RightMarker != null) RightMarker.SetActive(!rightOn);
        }

        bool Selecting(bool isRight) =>
            Hands != null && Hands.RightHanded == isRight && !Hands.IsBusy && Hands.Grip >= Hands.GrabThreshold;

        Material _discColour;

        /// <summary>
        /// White normally; yellow while pinching to pick from the bag; the disc's own colour while
        /// reaching for (or calling) the disc on the ground.
        /// </summary>
        Material MaterialFor(bool isRight)
        {
            if (Hands == null || Hands.RightHanded != isRight || Hands.IsBusy) return HandMaterial;
            var called = Hands.HoveringDisc != null ? Hands.HoveringDisc
                : (Hands.TargetingLieDisc && Hands.Hub != null ? Hands.Hub.LieDisc : null);
            if (called != null && called.Spec != null)
            {
                if (_discColour == null) _discColour = new Material(SelectMaterial != null ? SelectMaterial : HandMaterial);
                _discColour.SetColor("_BaseColor", called.Spec.Color);
                return _discColour;
            }
            return Selecting(isRight) && SelectMaterial != null ? SelectMaterial : HandMaterial;
        }

        void Show(Renderer[] rs, bool on, Material mat)
        {
            foreach (var r in rs)
            {
                if (r.enabled != on) r.enabled = on;
                if (on && r.sharedMaterial != mat) r.sharedMaterial = mat;
            }
        }
    }
}
