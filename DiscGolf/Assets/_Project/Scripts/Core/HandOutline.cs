using System.Collections.Generic;
using DiscGolf.Throwing;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace DiscGolf.Core
{
    /// <summary>
    /// Draws both tracked hands as a light outline (a line along each finger, joints as dots) so the
    /// player can see where their fingers are and when a pinch is closed. Works over passthrough.
    /// While a hand is tracked, the controller marker for that hand is hidden (the hand-interaction
    /// device drives the same marker, which otherwise shows as a block).
    /// </summary>
    public class HandOutline : MonoBehaviour
    {
        public Material LineMaterial;
        [Tooltip("Used while the throwing hand's pinch is closed (holding).")]
        public Material PinchMaterial;
        public float LineWidth = 0.006f;
        public float JointSize = 0.012f;
        public GameObject LeftMarker;
        public GameObject RightMarker;
        public HandThrowSource Hands;

        static readonly XRHandJointID[][] Chains =
        {
            new[] { XRHandJointID.Wrist, XRHandJointID.ThumbMetacarpal, XRHandJointID.ThumbProximal, XRHandJointID.ThumbDistal, XRHandJointID.ThumbTip },
            new[] { XRHandJointID.Wrist, XRHandJointID.IndexMetacarpal, XRHandJointID.IndexProximal, XRHandJointID.IndexIntermediate, XRHandJointID.IndexDistal, XRHandJointID.IndexTip },
            new[] { XRHandJointID.Wrist, XRHandJointID.MiddleMetacarpal, XRHandJointID.MiddleProximal, XRHandJointID.MiddleIntermediate, XRHandJointID.MiddleDistal, XRHandJointID.MiddleTip },
            new[] { XRHandJointID.Wrist, XRHandJointID.RingMetacarpal, XRHandJointID.RingProximal, XRHandJointID.RingIntermediate, XRHandJointID.RingDistal, XRHandJointID.RingTip },
            new[] { XRHandJointID.Wrist, XRHandJointID.LittleMetacarpal, XRHandJointID.LittleProximal, XRHandJointID.LittleIntermediate, XRHandJointID.LittleDistal, XRHandJointID.LittleTip },
            // Across the knuckles, so the hand reads as a hand and not a fan of sticks.
            new[] { XRHandJointID.IndexProximal, XRHandJointID.MiddleProximal, XRHandJointID.RingProximal, XRHandJointID.LittleProximal },
        };

        class HandView
        {
            public GameObject Root;
            public LineRenderer[] Lines;
            public Transform[] Tips;
        }

        HandView _left, _right;
        static readonly List<XRHandSubsystem> s_Subsystems = new List<XRHandSubsystem>();
        Mesh _sphere;

        void Start()
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            _left = Build("Left Hand Outline");
            _right = Build("Right Hand Outline");
        }

        HandView Build(string name)
        {
            var v = new HandView { Root = new GameObject(name) };
            v.Root.transform.SetParent(transform, false);
            v.Lines = new LineRenderer[Chains.Length];
            for (int i = 0; i < Chains.Length; i++)
            {
                var go = new GameObject("Line " + i);
                go.transform.SetParent(v.Root.transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = LineMaterial;
                lr.widthMultiplier = LineWidth;
                lr.positionCount = Chains[i].Length;
                lr.useWorldSpace = true;
                lr.numCapVertices = 3;
                lr.numCornerVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                v.Lines[i] = lr;
            }
            // Dots on the five fingertips.
            v.Tips = new Transform[5];
            for (int i = 0; i < 5; i++)
            {
                var go = new GameObject("Tip " + i);
                go.transform.SetParent(v.Root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _sphere;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = LineMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.transform.localScale = Vector3.one * JointSize;
                v.Tips[i] = go.transform;
            }
            v.Root.SetActive(false);
            return v;
        }

        XRHandSubsystem Subsystem()
        {
            SubsystemManager.GetSubsystems(s_Subsystems);
            foreach (var s in s_Subsystems) if (s.running) return s;
            return null;
        }

        void LateUpdate()
        {
            var rig = XRRig.Instance;
            var s = Subsystem();
            bool leftOn = s != null && rig != null && Draw(_left, s.leftHand, rig, false);
            bool rightOn = s != null && rig != null && Draw(_right, s.rightHand, rig, true);
            if (LeftMarker != null) LeftMarker.SetActive(!leftOn);
            if (RightMarker != null) RightMarker.SetActive(!rightOn);
        }

        bool Draw(HandView v, XRHand hand, XRRig rig, bool isRight)
        {
            if (v == null) return false;
            if (!hand.isTracked) { if (v.Root.activeSelf) v.Root.SetActive(false); return false; }
            if (!v.Root.activeSelf) v.Root.SetActive(true);

            bool throwingHand = Hands != null && Hands.RightHanded == isRight;
            bool pinched = throwingHand && (Hands.IsBusy || Hands.Grip >= Hands.GrabThreshold);
            var mat = pinched && PinchMaterial != null ? PinchMaterial : LineMaterial;

            for (int c = 0; c < Chains.Length; c++)
            {
                var lr = v.Lines[c];
                lr.sharedMaterial = mat;
                var chain = Chains[c];
                for (int j = 0; j < chain.Length; j++)
                {
                    if (hand.GetJoint(chain[j]).TryGetPose(out var p))
                        lr.SetPosition(j, rig.ToWorld(p).position);
                }
            }
            for (int t = 0; t < 5; t++)
            {
                var tipId = Chains[t][Chains[t].Length - 1];
                if (hand.GetJoint(tipId).TryGetPose(out var p))
                    v.Tips[t].position = rig.ToWorld(p).position;
                v.Tips[t].GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
            return true;
        }
    }
}
