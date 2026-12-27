using DiscGolf.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Aim by looking: while you hold a disc, look at where you want it to land and a soft dashed
    /// flight line shows the way there. The throw's gentle aim assist then leans toward that spot
    /// (toward the basket when you look near it). Uses the eyes where the headset tracks them
    /// (PICO 4 Pro / 4 Ultra, via OpenXR eye gaze), and where you face otherwise (Quest 2 and 3).
    /// </summary>
    public class GazeAim : MonoBehaviour
    {
        public ThrowInput Hub;
        [Tooltip("The basket: the aim snaps to it when you look within SnapRadius of it.")]
        public Transform Basket;
        public Material LineMaterial;
        public float SnapRadius = 6f;
        public float MaxDistance = 220f;
        [Tooltip("Ground and obstacles the gaze can land on.")]
        public LayerMask Ground = ~0;

        public bool UsingEyes { get; private set; }
        public Vector3 Point { get; private set; }

        InputAction _eyePos, _eyeRot, _eyeTracked;
        LineRenderer _line, _ring;
        Transform _marker;
        Vector3 _smoothed;
        bool _has;
        float _lastAiming = -10f;
        bool _loggedEyes;

        void Awake()
        {
            _eyePos = new InputAction("Eye position", InputActionType.Value, "<EyeGaze>/pose/position");
            _eyeRot = new InputAction("Eye rotation", InputActionType.Value, "<EyeGaze>/pose/rotation");
            _eyeTracked = new InputAction("Eye tracked", InputActionType.Button, "<EyeGaze>/pose/isTracked");
            _eyePos.Enable(); _eyeRot.Enable(); _eyeTracked.Enable();

            _marker = new GameObject("Gaze Aim Point").transform;
            _line = MakeLine("Gaze Aim Line", 0.035f);
            _ring = MakeLine("Gaze Aim Ring", 0.03f);
            _ring.loop = true;
        }

        void OnDestroy() { _eyePos?.Dispose(); _eyeRot?.Dispose(); _eyeTracked?.Dispose(); }

        LineRenderer MakeLine(string name, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = LineMaterial;
            l.widthMultiplier = width;
            l.textureMode = LineTextureMode.Stretch;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            l.useWorldSpace = true;
            l.enabled = false;
            return l;
        }

        bool GazeRay(XRRig rig, out Ray ray)
        {
            ray = default;
            if (_eyeTracked.IsPressed() || _eyeRot.ReadValue<Quaternion>() != default(Quaternion))
            {
                var rot = _eyeRot.ReadValue<Quaternion>();
                if (rot.w != 0f || rot.x != 0f || rot.y != 0f || rot.z != 0f)
                {
                    var p = rig.ToWorld(new Pose(_eyePos.ReadValue<Vector3>(), rot));
                    ray = new Ray(p.position + p.rotation * Vector3.forward * 0.6f, p.rotation * Vector3.forward);
                    if (!UsingEyes && !_loggedEyes) { _loggedEyes = true; Debug.Log("[DISX] Gaze aim: using eye tracking"); }
                    UsingEyes = true;
                    return true;
                }
            }
            UsingEyes = false;
            if (rig.Head == null) return false;
            ray = new Ray(rig.Head.transform.position + rig.Head.transform.forward * 0.6f, rig.Head.transform.forward);
            return true;
        }

        void Update()
        {
            var rig = XRRig.Instance;
            if (Hub == null) Hub = ThrowInput.Instance;
            if (rig == null || Hub == null) return;

            var src = Hub.ActiveSource;
            bool holding = src != null && src.HeldDisc != null;
            bool caddie = src != null && !(src is TrackedThrowSource);
            bool aiming = (holding || caddie) && !Hub.ThrowsLocked;

            _has = false;
            if (aiming && GazeRay(rig, out var ray) && Physics.Raycast(ray, out var hit, MaxDistance, Ground, QueryTriggerInteraction.Ignore))
            {
                Vector3 p = hit.point;
                if (Basket != null && Vector3.ProjectOnPlane(p - Basket.position, Vector3.up).magnitude < SnapRadius) p = Basket.position;
                _smoothed = Vector3.Distance(_smoothed, p) > 25f ? p : Vector3.Lerp(_smoothed, p, 1f - Mathf.Exp(-Time.deltaTime * 6f));
                Point = _smoothed;
                _marker.position = _smoothed;
                _has = true;
                _lastAiming = Time.time;
            }

            // Aim assist leans toward the gaze point; back to the basket once you stop aiming.
            bool snapped = Basket != null && Vector3.Distance(_marker.position, Basket.position) < 0.01f;
            Hub.AimTarget = (Time.time - _lastAiming < 0.6f && !snapped) ? _marker : Basket;

            _line.enabled = _ring.enabled = _has && holding;
            if (!_line.enabled) return;

            Vector3 from = src.HeldDisc != null ? src.HeldDisc.transform.position : rig.HeadPosition + Vector3.down * 0.4f;
            Vector3 to = _smoothed;
            float d = Vector3.ProjectOnPlane(to - from, Vector3.up).magnitude;
            float apex = Mathf.Clamp(d * 0.12f, 0.5f, 14f);
            const int N = 48;
            _line.positionCount = N;
            for (int i = 0; i < N; i++)
            {
                float t = i / (float)(N - 1);
                Vector3 p = Vector3.Lerp(from, to, t) + Vector3.up * (4f * apex * t * (1f - t));
                _line.SetPosition(i, p);
            }
            _line.widthMultiplier = Mathf.Lerp(0.02f, 0.12f, Mathf.Clamp01(d / 120f));
            const int R = 32;
            float radius = 0.5f + d * 0.015f;
            _ring.positionCount = R;
            for (int i = 0; i < R; i++)
            {
                float a = i / (float)R * Mathf.PI * 2f;
                _ring.SetPosition(i, to + new Vector3(Mathf.Cos(a), 0.05f, Mathf.Sin(a)) * radius);
            }
        }
    }
}
