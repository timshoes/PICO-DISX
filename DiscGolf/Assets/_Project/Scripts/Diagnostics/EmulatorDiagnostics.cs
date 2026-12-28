using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DiscGolf.Core;
using DiscGolf.Platform;
using DiscGolf.Throwing;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.XR.Hands;
using UnityEngine.XR.OpenXR;

namespace DiscGolf.Diagnostics
{
    /// <summary>
    /// The day-one emulator test, built into the app. A floating panel (and logcat lines tagged
    /// [DISX_DIAG], and a JSON file in persistentDataPath) answers:
    /// does XR start, do hand joints reach Unity, which controllers and buttons arrive, what happens
    /// when passthrough is requested, does the microphone record, and is the network reachable.
    /// Controls: H / left thumbstick click hides the panel, B / X cycles passthrough and backdrop,
    /// M / Y cycles the throw input mode.
    /// </summary>
    public class EmulatorDiagnostics : MonoBehaviour
    {
        public Text PanelText;
        public Transform Panel;
        public PassthroughBackdrop Backdrop;
        public HandThrowSource Hands;
        public float PanelDistance = 2.0f;
        public float FollowSpeed = 2.5f;

        [Header("Network test")]
        public string[] NetworkUrls = { "https://www.google.com/generate_204", "https://api.anthropic.com/" };
        public float NetworkRetrySeconds = 30f;

        readonly StringBuilder _sb = new StringBuilder(4096);
        readonly Dictionary<string, string> _network = new Dictionary<string, string>();
        readonly Dictionary<string, string> _lastPressed = new Dictionary<string, string>();
        readonly List<string> _deviceEvents = new List<string>();
        readonly List<UnityEngine.XR.InputDevice> _xrDevices = new List<UnityEngine.XR.InputDevice>();

        AudioClip _micClip;
        string _micDevice;
        string _micStatus = "not started";
        float _micLevel, _micPeak;
        float[] _micBuffer = new float[1024];

        int _maxJointsSeen;
        bool _handJointsEverSeen;
        float _nextText, _nextLog;

        InputAction _toggleHud, _cycleBackdrop, _cycleMode;

        string ReportPath => Path.Combine(Application.persistentDataPath, "disx_diag.json");

        void OnEnable()
        {
            InputSystem.onDeviceChange += OnDeviceChange;
            _toggleHud = Button("<Keyboard>/h", "<XRController>{LeftHand}/primary2DAxisClick");
            _cycleBackdrop = Button("<Keyboard>/b", "<XRController>{LeftHand}/primaryButton");
            _cycleMode = Button("<Keyboard>/m", "<XRController>{LeftHand}/secondaryButton");
        }

        void OnDisable()
        {
            InputSystem.onDeviceChange -= OnDeviceChange;
            _toggleHud?.Dispose(); _cycleBackdrop?.Dispose(); _cycleMode?.Dispose();
        }

        static InputAction Button(params string[] bindings)
        {
            var a = new InputAction(type: InputActionType.Button);
            foreach (var b in bindings) a.AddBinding(b);
            a.Enable();
            return a;
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (change != InputDeviceChange.Added && change != InputDeviceChange.Removed) return;
            string line = $"{Time.time:0.0}s {change} {device.name} ({device.layout})";
            _deviceEvents.Add(line);
            if (_deviceEvents.Count > 6) _deviceEvents.RemoveAt(0);
            Debug.Log("[DISX_DIAG] device " + line);
        }

        IEnumerator Start()
        {
            Debug.Log($"[DISX_DIAG] start: device '{SystemInfo.deviceModel}' os '{SystemInfo.operatingSystem}' report {ReportPath}");
            // The test panel is for us, not for players or judges: hidden until the left stick (or H) is clicked.
            if (Panel != null) Panel.gameObject.SetActive(false);
            StartCoroutine(MicTest());
            while (true)
            {
                foreach (var url in NetworkUrls) yield return Ping(url);
                yield return new WaitForSeconds(NetworkRetrySeconds);
            }
        }

        IEnumerator Ping(string url)
        {
            float t0 = Time.realtimeSinceStartup;
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 8;
                yield return req.SendWebRequest();
                int ms = Mathf.RoundToInt((Time.realtimeSinceStartup - t0) * 1000f);
                // Any HTTP status (even 404) proves the network path works.
                string result = req.responseCode > 0
                    ? $"OK HTTP {req.responseCode} in {ms} ms"
                    : $"FAIL {req.result}: {req.error}";
                _network[url] = result;
                Debug.Log($"[DISX_DIAG] network {url}: {result}");
            }
        }

        IEnumerator MicTest()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
            {
                _micStatus = "asking for microphone permission";
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
                float wait = 0f;
                while (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone) && wait < 30f)
                {
                    wait += 0.5f;
                    yield return new WaitForSeconds(0.5f);
                }
                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
                {
                    _micStatus = "FAIL: microphone permission not granted";
                    Debug.Log("[DISX_DIAG] mic: " + _micStatus);
                    yield break;
                }
            }
#endif
            var devices = Microphone.devices;
            if (devices.Length == 0)
            {
                _micStatus = "FAIL: no microphone devices";
                Debug.Log("[DISX_DIAG] mic: " + _micStatus);
                yield break;
            }
            _micDevice = devices[0];
            _micClip = Microphone.Start(_micDevice, true, 1, 16000);
            float started = Time.realtimeSinceStartup;
            while (Microphone.GetPosition(_micDevice) <= 0 && Time.realtimeSinceStartup - started < 3f) yield return null;
            _micStatus = Microphone.GetPosition(_micDevice) > 0
                ? $"recording from '{_micDevice}' ({devices.Length} device(s))"
                : $"FAIL: '{_micDevice}' started but no samples arrived";
            Debug.Log("[DISX_DIAG] mic: " + _micStatus);
        }

        void Update()
        {
            if (_toggleHud.WasPressedThisFrame() && Panel != null) Panel.gameObject.SetActive(!Panel.gameObject.activeSelf);
            if (_cycleBackdrop.WasPressedThisFrame() && Backdrop != null) Backdrop.Cycle();
            if (_cycleMode.WasPressedThisFrame() && ThrowInput.Instance != null) ThrowInput.Instance.CycleMode();

            SampleMic();
            TrackPresses();
            FollowHead();

            if (Time.unscaledTime >= _nextText)
            {
                _nextText = Time.unscaledTime + 0.25f;
                string report = BuildReport();
                if (PanelText != null) PanelText.text = report;
                if (Time.unscaledTime >= _nextLog)
                {
                    _nextLog = Time.unscaledTime + 5f;
                    Debug.Log("[DISX_DIAG] report\n" + report);
                    WriteJson();
                }
            }
        }

        void SampleMic()
        {
            if (_micClip == null || string.IsNullOrEmpty(_micDevice)) return;
            int pos = Microphone.GetPosition(_micDevice) - _micBuffer.Length;
            if (pos < 0) return;
            _micClip.GetData(_micBuffer, pos);
            float sum = 0f;
            for (int i = 0; i < _micBuffer.Length; i++) sum += _micBuffer[i] * _micBuffer[i];
            _micLevel = Mathf.Sqrt(sum / _micBuffer.Length);
            _micPeak = Mathf.Max(_micPeak * 0.995f, _micLevel);
        }

        void TrackPresses()
        {
            foreach (var device in InputSystem.devices)
            {
                if (device is Keyboard) continue; // keyboards have 100+ keys; the throw keys are listed in the help line
                foreach (var control in device.allControls)
                {
                    if (control is ButtonControl b && !control.synthetic && b.wasPressedThisFrame)
                        _lastPressed[device.name] = $"{control.name} @ {Time.time:0.0}s";
                }
            }
        }

        void FollowHead()
        {
            var rig = XRRig.Instance;
            if (Panel == null || rig == null || rig.Head == null) return;
            Vector3 fwd = rig.BodyForward;
            // Left of centre and a little low, so the throw area stays clear.
            Vector3 target = rig.HeadPosition + Quaternion.AngleAxis(-28f, Vector3.up) * fwd * PanelDistance + Vector3.down * 0.15f;
            Panel.position = Vector3.Lerp(Panel.position, target, Time.deltaTime * FollowSpeed);
            Vector3 look = Panel.position - rig.HeadPosition;
            if (look.sqrMagnitude > 1e-4f) Panel.rotation = Quaternion.LookRotation(look, Vector3.up);
        }

        string BuildReport()
        {
            var sb = _sb;
            sb.Clear();
            sb.AppendLine("<b>PICO-DISX  Day-one emulator test</b>");
            if (PerfMonitor.Summary.Length > 0) sb.AppendLine("<b>Performance</b>  " + PerfMonitor.Summary);
            sb.AppendLine($"{Application.productName} {Application.version} | Unity {Application.unityVersion} | {SystemInfo.deviceModel} | {Screen.width}x{Screen.height}");
            sb.AppendLine();

            // XR
            bool xr = XRRig.XRActive;
            var head = XRRig.Instance != null ? XRRig.Instance.HeadPosition : Vector3.zero;
            sb.AppendLine($"<b>XR</b> {(xr ? "running" : "NOT running")} | loader {XRRig.ActiveLoaderName} | head at ({head.x:0.00}, {head.y:0.00}, {head.z:0.00})");
            if (xr)
            {
                sb.AppendLine($"  OpenXR runtime {OpenXRRuntime.name} {OpenXRRuntime.version}, API {OpenXRRuntime.apiVersion}");
                sb.AppendLine($"  ext hand_tracking {Ext("XR_EXT_hand_tracking")}  hand_interaction {Ext("XR_EXT_hand_interaction")}  " +
                              $"eye_gaze {Ext("XR_EXT_eye_gaze_interaction")}  FB_passthrough {Ext("XR_FB_passthrough")}");
            }

            // Hands
            sb.AppendLine();
            var hs = Hands != null ? Hands.Subsystem : null;
            if (hs == null) sb.AppendLine("<b>Hands</b> no XRHandSubsystem (hand tracking feature off or unsupported)");
            else
            {
                int l = HandThrowSource.ValidJointCount(hs.leftHand);
                int r = HandThrowSource.ValidJointCount(hs.rightHand);
                _maxJointsSeen = Mathf.Max(_maxJointsSeen, Mathf.Max(l, r));
                if (l > 0 || r > 0) _handJointsEverSeen = true;
                sb.AppendLine($"<b>Hands</b> subsystem {(hs.running ? "running" : "stopped")} | left {(hs.leftHand.isTracked ? "TRACKED" : "-")} {l}/26 joints | " +
                              $"right {(hs.rightHand.isTracked ? "TRACKED" : "-")} {r}/26 joints | max seen {_maxJointsSeen} | " +
                              $"<b>{(_handJointsEverSeen ? "PASS: joints reached Unity" : "no joints yet")}</b>");
            }

            // Throw input
            var hub = ThrowInput.Instance;
            if (hub != null)
            {
                sb.AppendLine();
                sb.AppendLine($"<b>Throw</b> mode {hub.Mode} -> active {(hub.ActiveSource != null ? hub.ActiveSource.Mode.ToString() : "none")} | throws {hub.ThrowCount}");
                foreach (var s in hub.Sources)
                    if (s != null) sb.AppendLine($"  {s.Mode}: {(s.IsAvailable ? "" : "(unavailable) ")}{s.Status}");
                sb.AppendLine($"  last: {hub.LastResult}");
                var hole = FindAnyObjectByType<DiscGolf.Course.HoleFlow>();
                if (hole != null) sb.AppendLine($"<b>{hole.HoleName}</b> par {hole.Par} | strokes {hole.Strokes} | {hole.Status}");
            }

            // Input devices
            sb.AppendLine();
            sb.AppendLine($"<b>Input devices</b> ({InputSystem.devices.Count})");
            int hidden = 0;
            foreach (var d in InputSystem.devices)
            {
                if (IsNoiseDevice(d) && !_lastPressed.ContainsKey(d.name)) { hidden++; continue; }
                string usages = d.usages.Count > 0 ? " {" + string.Join(",", d.usages) + "}" : "";
                _lastPressed.TryGetValue(d.name, out var last);
                sb.AppendLine($"  {d.name} [{d.layout}]{usages}{(last != null ? "  last button: " + last : "")}");
            }
            if (hidden > 0) sb.AppendLine($"  (+{hidden} Android keyboards, touchscreens, pens and sensors)");
            UnityEngine.XR.InputDevices.GetDevices(_xrDevices);
            if (_xrDevices.Count > 0)
            {
                sb.Append("  XR devices: ");
                foreach (var d in _xrDevices) sb.Append(d.name).Append(" (").Append(d.characteristics).Append("); ");
                sb.AppendLine();
            }
            if (Mouse.current != null)
                sb.AppendLine($"  mouse at {Mouse.current.position.ReadValue()}");
            foreach (var e in _deviceEvents) sb.AppendLine("  " + e);

            // Passthrough
            sb.AppendLine();
            sb.AppendLine($"<b>Passthrough</b> {(Backdrop != null ? Backdrop.Status : "no PassthroughBackdrop")}");
            if (Backdrop != null) sb.AppendLine($"  support: {Backdrop.PassthroughSupport}");

            // Mic
            sb.AppendLine();
            int bars = Mathf.Clamp(Mathf.RoundToInt(_micLevel * 200f), 0, 30);
            sb.AppendLine($"<b>Mic</b> {_micStatus} | level {new string('|', bars)}{new string('.', 30 - bars)} peak {_micPeak:0.000}" +
                          (_micPeak > 0.01f ? "  <b>PASS: sound heard</b>" : ""));

            // Network
            sb.AppendLine();
            sb.Append("<b>Network</b>");
            if (_network.Count == 0) sb.Append(" testing...");
            sb.AppendLine();
            foreach (var kv in _network) sb.AppendLine($"  {kv.Key}: {kv.Value}");

            sb.AppendLine();
            sb.AppendLine("Keys: H panel | B passthrough/backdrop | M throw mode | R replay hole | F backhand/forehand | Tab disc | click and drag back: Caddie throw");
            sb.AppendLine("Left controller: X passthrough/backdrop | Y throw mode | grip replay hole | stick click panel.  Right: A disc | B backhand/forehand");
            return sb.ToString();
        }

        static bool IsNoiseDevice(InputDevice d) =>
            d is Keyboard || d is Pen || d is Touchscreen || d is Sensor;

        static string Ext(string name) => OpenXRRuntime.IsExtensionEnabled(name) ? "yes" : "no";

        void WriteJson()
        {
            try
            {
                var hs = Hands != null ? Hands.Subsystem : null;
                var hub = ThrowInput.Instance;
                var j = new StringBuilder();
                j.Append("{");
                J(j, "time", Time.realtimeSinceStartup.ToString("0.0")); j.Append(',');
                J(j, "device", SystemInfo.deviceModel); j.Append(',');
                J(j, "xrRunning", XRRig.XRActive ? "true" : "false"); j.Append(',');
                J(j, "loader", XRRig.ActiveLoaderName); j.Append(',');
                J(j, "head", XRRig.Instance != null ? XRRig.Instance.HeadPosition.ToString("0.00") : ""); j.Append(',');
                J(j, "openxrRuntime", XRRig.XRActive ? OpenXRRuntime.name + " " + OpenXRRuntime.version : ""); j.Append(',');
                J(j, "extHandTracking", XRRig.XRActive ? Ext("XR_EXT_hand_tracking") : "n/a"); j.Append(',');
                J(j, "handSubsystem", hs == null ? "none" : hs.running ? "running" : "stopped"); j.Append(',');
                J(j, "maxHandJoints", _maxJointsSeen.ToString()); j.Append(',');
                J(j, "handJointsEverSeen", _handJointsEverSeen ? "true" : "false"); j.Append(',');
                J(j, "throwMode", hub != null ? hub.Mode + "->" + (hub.ActiveSource != null ? hub.ActiveSource.Mode.ToString() : "none") : ""); j.Append(',');
                J(j, "throws", hub != null ? hub.ThrowCount.ToString() : "0"); j.Append(',');
                J(j, "lastThrow", hub != null ? hub.LastResult : ""); j.Append(',');
                var devices = new List<string>();
                foreach (var d in InputSystem.devices)
                {
                    if (IsNoiseDevice(d) && !_lastPressed.ContainsKey(d.name)) continue;
                    _lastPressed.TryGetValue(d.name, out var last);
                    devices.Add($"{d.name} [{d.layout}] {string.Join(",", d.usages)} last={last}");
                }
                J(j, "inputDevices", string.Join(" | ", devices)); j.Append(',');
                J(j, "passthrough", Backdrop != null ? Backdrop.Status : ""); j.Append(',');
                J(j, "passthroughSupport", Backdrop != null ? Backdrop.PassthroughSupport : ""); j.Append(',');
                J(j, "mic", _micStatus); j.Append(',');
                J(j, "micPeak", _micPeak.ToString("0.0000")); j.Append(',');
                var net = new List<string>();
                foreach (var kv in _network) net.Add(kv.Key + " " + kv.Value);
                J(j, "network", string.Join(" | ", net));
                j.Append("}");
                File.WriteAllText(ReportPath, j.ToString());
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[DISX_DIAG] could not write report: " + e.Message);
            }
        }

        static void J(StringBuilder j, string key, string value)
        {
            j.Append('"').Append(key).Append("\":\"")
             .Append((value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " "))
             .Append('"');
        }
    }
}
