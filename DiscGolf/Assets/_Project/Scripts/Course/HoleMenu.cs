using System;
using System.Collections.Generic;
using DiscGolf.Core;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace DiscGolf.Course
{
    /// <summary>
    /// Hand-only controls (no controllers needed): poke buttons with an index fingertip.
    /// - When a hole is complete, Replay and Next hole buttons appear in front of you.
    /// - Turn your left palm toward your face for a small menu above it: Replay and Next hole.
    /// Works with any OpenXR hand tracking (PICO and Quest).
    /// </summary>
    public class HoleMenu : MonoBehaviour
    {
        public HoleFlow Hole;
        public Material ButtonMaterial;
        public Material ButtonPressedMaterial;
        [Tooltip("How directly the left palm must face your eyes to open the palm menu (0..1).")]
        public float PalmFacing = 0.55f;
        [Tooltip("Controller tips that can also press buttons (tracked controller transforms).")]
        public Transform[] ControllerTips;

        class Button
        {
            public Transform Root;
            public Renderer Face;
            public Vector3 Size;
            public Action OnPress;
            public bool FingerInside;
            public float FlashUntil;
        }

        readonly List<Button> _buttons = new List<Button>();
        public static readonly List<HoleMenu> All = new List<HoleMenu>();
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        /// <summary>
        /// The button this ray points at: a direct hit, or failing that the nearest one within
        /// <see cref="PointTolerance"/> degrees of the ray (a pointer is hard to hold on a small
        /// button, especially with a mouse in the emulator). Null when it points at none.
        /// </summary>
        static Button Pick(Ray ray, out HoleMenu menu, out Vector3 point)
        {
            menu = null; point = default;
            Button best = null; float bestT = 4f;
            foreach (var m in All)
                foreach (var b in m._buttons)
                {
                    if (!b.Root.gameObject.activeInHierarchy) continue;
                    Vector3 o = b.Root.InverseTransformPoint(ray.origin);
                    Vector3 d = b.Root.InverseTransformDirection(ray.direction);
                    Vector3 half = new Vector3(b.Size.x * 0.5f + 0.01f, b.Size.y * 0.5f + 0.01f, b.Size.z * 0.5f + 0.02f);
                    float tMin = 0f, tMax = float.MaxValue; bool hit = true;
                    for (int i = 0; i < 3 && hit; i++)
                    {
                        if (Mathf.Abs(d[i]) < 1e-6f) { if (Mathf.Abs(o[i]) > half[i]) hit = false; continue; }
                        float t1 = (-half[i] - o[i]) / d[i], t2 = (half[i] - o[i]) / d[i];
                        if (t1 > t2) { float s = t1; t1 = t2; t2 = s; }
                        tMin = Mathf.Max(tMin, t1); tMax = Mathf.Min(tMax, t2);
                        if (tMin > tMax) hit = false;
                    }
                    float dist = tMin * b.Root.TransformVector(d).magnitude;
                    if (hit && dist < bestT) { bestT = dist; best = b; menu = m; point = ray.origin + ray.direction.normalized * dist; }
                }
            if (best != null) return best;
            float bestAngle = PointTolerance;
            foreach (var m in All)
                foreach (var b in m._buttons)
                {
                    if (!b.Root.gameObject.activeInHierarchy) continue;
                    Vector3 to = b.Root.position - ray.origin;
                    if (to.magnitude > 3f) continue;
                    float a = Vector3.Angle(ray.direction, to);
                    if (a < bestAngle) { bestAngle = a; best = b; menu = m; point = b.Root.position; }
                }
            return best;
        }

        /// <summary>Degrees off a button that still count as pointing at it.</summary>
        public const float PointTolerance = 7f;

        /// <summary>Is this ray on a button? <paramref name="point"/>: where, for the pointer dot.</summary>
        public static bool Hovering(Ray ray, out Vector3 point) => Pick(ray, out _, out point) != null;

        /// <summary>Is any card or hole button showing within <paramref name="degrees"/> of this ray (show the pointer)?</summary>
        public static bool NearAny(Ray ray, float degrees)
        {
            foreach (var m in All)
                foreach (var b in m._buttons)
                    if (b.Root.gameObject.activeInHierarchy && (b.Root.position - ray.origin).magnitude < 3f &&
                        Vector3.Angle(ray.direction, b.Root.position - ray.origin) < degrees) return true;
            return false;
        }

        /// <summary>
        /// Press the button this ray points at (pinch or trigger with a pointer: the PICO emulator,
        /// a controller ray, a hand ray). Returns false when it points at none.
        /// </summary>
        public static bool PressByRay(Ray ray)
        {
            var best = Pick(ray, out var bestMenu, out _);
            if (best == null)
            {
                int shown = 0; foreach (var m in All) foreach (var b in m._buttons) if (b.Root.gameObject.activeInHierarchy) shown++;
                if (shown > 0) Debug.Log($"[DISX] Pointer press missed {shown} buttons: ray from {ray.origin:F2} toward {ray.direction:F2}");
                // A pointer that is not pointing at any button (the emulator always aims straight ahead):
                // once a hole is done, a pinch anywhere goes on to the next one.
                foreach (var m in All)
                    if (m.Hole != null && m.Hole.Complete && m._completeShown && Time.time - m._completeAt > 1.5f)
                    {
                        Debug.Log("[DISX] Pinch after the hole: next hole");
                        m._cooldownUntil = Time.time + 0.8f;
                        m.Hole.NextHole();
                        return true;
                    }
                return false;
            }
            if (Time.time <= bestMenu._cooldownUntil) return true;
            bestMenu._cooldownUntil = Time.time + 0.8f;
            best.FlashUntil = Time.time + 0.25f;
            Debug.Log($"[DISX] Button pointed and pressed: {best.Root.name}");
            best.OnPress?.Invoke();
            return true;
        }
        Transform _completePanel, _palmMenu;
        bool _completeShown;
        TextMesh _nextLabel, _palmNextLabel;
        float _cooldownUntil;
        float _completeAt;
        static readonly List<XRHandSubsystem> s_Subsystems = new List<XRHandSubsystem>();

        void Start()
        {
            _completePanel = new GameObject("Hole Complete Buttons").transform;
            _completePanel.SetParent(transform, false);
            AddButton(_completePanel, "Replay", new Vector3(-0.11f, 0f, 0f), new Vector3(0.18f, 0.08f, 0.03f), () => Hole.Restart());
            _nextLabel = AddButton(_completePanel, "Next hole", new Vector3(0.11f, 0f, 0f), new Vector3(0.18f, 0.08f, 0.03f), () => Hole.NextHole());
            _completePanel.gameObject.SetActive(false);

            _palmMenu = new GameObject("Left Palm Menu").transform;
            _palmMenu.SetParent(transform, false);
            AddButton(_palmMenu, "Replay", new Vector3(0f, 0.045f, 0f), new Vector3(0.11f, 0.04f, 0.02f), () => Hole.Restart());
            _palmNextLabel = AddButton(_palmMenu, "Next hole", new Vector3(0f, -0.005f, 0f), new Vector3(0.11f, 0.04f, 0.02f), () => Hole.NextHole());
            _palmMenu.gameObject.SetActive(false);
        }

        /// <summary>A poke button on <paramref name="parent"/>; returns its label so it can change.</summary>
        public TextMesh AddButton(Transform parent, string label, Vector3 localPos, Vector3 size, Action onPress)
        {
            var root = new GameObject("Button " + label).transform;
            root.SetParent(parent, false);
            root.localPosition = localPos;
            var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
            face.name = "Face";
            Destroy(face.GetComponent<Collider>());
            face.transform.SetParent(root, false);
            face.transform.localScale = size;
            var r = face.GetComponent<Renderer>();
            r.sharedMaterial = ButtonMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var text = new GameObject("Label");
            text.transform.SetParent(root, false);
            text.transform.localPosition = new Vector3(0f, 0f, -size.z * 0.5f - 0.002f);
            var tm = text.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.font = font;
            text.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            tm.text = label;
            tm.fontSize = 64;
            tm.characterSize = size.y * 0.06f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;

            _buttons.Add(new Button { Root = root, Face = r, Size = size, OnPress = onPress });
            return tm;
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
            if (rig == null || Hole == null) return;
            var s = Subsystem();
            string next = Hole.RoundComplete ? "New round" : "Next hole";
            if (_nextLabel != null && _nextLabel.text != next) _nextLabel.text = next;
            if (_palmNextLabel != null && _palmNextLabel.text != next) _palmNextLabel.text = next;

            // Complete panel: placed once in front of you when the hole ends.
            if (Hole.Complete && !_completeShown)
            {
                Vector3 fwd = rig.BodyForward;
                Vector3 pos = rig.HeadPosition + fwd * 0.45f + Vector3.down * 0.3f;
                _completePanel.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - rig.HeadPosition, Vector3.up));
                _completePanel.gameObject.SetActive(true);
                _completeShown = true;
                _completeAt = Time.time;
            }
            else if (!Hole.Complete && _completeShown)
            {
                _completePanel.gameObject.SetActive(false);
                _completeShown = false;
            }

            // Palm menu: above the left palm while it faces your eyes.
            bool palmUp = false;
            if (s != null && s.leftHand.isTracked && s.leftHand.GetJoint(XRHandJointID.Palm).TryGetPose(out var palmLocal))
            {
                var palm = rig.ToWorld(palmLocal);
                Vector3 normal = palm.rotation * Vector3.down; // OpenXR: the palm faces -Y
                Vector3 toHead = (rig.HeadPosition - palm.position).normalized;
                palmUp = Vector3.Dot(normal, toHead) > PalmFacing;
                if (palmUp)
                {
                    Vector3 pos = palm.position + Vector3.up * 0.09f + normal * 0.03f;
                    _palmMenu.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - rig.HeadPosition, Vector3.up));
                }
            }
            if (_palmMenu.gameObject.activeSelf != palmUp) _palmMenu.gameObject.SetActive(palmUp);

            // Pokes: either index fingertip (the right one for the palm menu, as the left hand holds it).
            var tips = new List<Vector3>(2);
            if (s != null)
            {
                if (s.rightHand.isTracked && s.rightHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var rt)) tips.Add(rig.ToWorld(rt).position);
                if (s.leftHand.isTracked && !palmUp && s.leftHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var lt)) tips.Add(rig.ToWorld(lt).position);
            }
            if (ControllerTips != null)
                foreach (var c in ControllerTips)
                    if (c != null && c.gameObject.activeInHierarchy && (c.parent != null ? c.parent.localPosition : c.localPosition).sqrMagnitude > 1e-4f) tips.Add(c.position);

            foreach (var b in _buttons)
            {
                bool active = b.Root.gameObject.activeInHierarchy;
                bool inside = false;
                if (active)
                    foreach (var tip in tips)
                    {
                        Vector3 p = b.Root.InverseTransformPoint(tip);
                        if (Mathf.Abs(p.x) <= b.Size.x * 0.5f && Mathf.Abs(p.y) <= b.Size.y * 0.5f && Mathf.Abs(p.z) <= b.Size.z * 0.5f + 0.015f)
                        { inside = true; break; }
                    }
                if (inside && !b.FingerInside && Time.time > _cooldownUntil)
                {
                    _cooldownUntil = Time.time + 0.8f;
                    b.FlashUntil = Time.time + 0.25f;
                    Debug.Log($"[DISX] Button pressed: {b.Root.name}");
                    b.OnPress?.Invoke();
                }
                b.FingerInside = inside;
                var mat = Time.time < b.FlashUntil && ButtonPressedMaterial != null ? ButtonPressedMaterial : ButtonMaterial;
                if (b.Face.sharedMaterial != mat) b.Face.sharedMaterial = mat;
            }
        }
    }
}
