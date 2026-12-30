using System.Collections.Generic;
using DiscGolf.Core;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;

namespace DiscGolf.Course
{
    /// <summary>
    /// The floating scorecard. It shows the hole, par, throws, the distance of each throw, the
    /// distance left, the wind, and a small map of the hole with you on it. It has Restart, Redo
    /// (free, marked on the card) and Exit buttons. Pinch its top bar (or squeeze a grip near it)
    /// and move your hand to put it anywhere; it stays there.
    /// </summary>
    public class RoundCard : MonoBehaviour
    {
        public HoleFlow Hole;
        public HoleMenu Menu;
        public Material PanelMaterial;
        public Material BarMaterial;
        public Material MapMaterial;
        [Tooltip("Tracked controller transforms, left then right, for grip-to-move.")]
        public Transform[] Controllers;
        [Tooltip("Hidden until the room has opened.")]
        public ArrivalFlow Arrival;

        const float W = 0.40f, H = 0.30f;
        const int MapW = 72, MapH = 120;

        Transform _panel, _bar;
        TextMesh _title, _body, _shots, _windText, _exitLabel;
        Transform _windArrow;
        Texture2D _map;
        Color32[] _px;
        float _nextDraw, _exitArmedUntil;
        bool _placed;
        int _grabHand = -1;            // 0 left, 1 right (hand or controller)
        Vector3 _grabOffset;
        Quaternion _grabRot;
        InputAction _gripL, _gripR;
        static readonly List<XRHandSubsystem> s_Subsystems = new List<XRHandSubsystem>();
        static Font s_Font;

        static string PowerText()
        {
            var hub = DiscGolf.Throwing.ThrowInput.Instance;
            float p = hub != null ? hub.PowerCalibration : 1f;
            return p < 1.05f ? "Power: real" : $"Power: x{p:0.0}";
        }

        static string CamText() => DiscCam.Mode == DiscCam.CamMode.Follow ? "Cam: ride" : "Cam: stay";

        void Start()
        {
            s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _panel = new GameObject("Round Card").transform;
            _panel.SetParent(transform, false);

            Quad("Panel", _panel, Vector3.zero, new Vector3(W, H, 0.008f), PanelMaterial);
            _bar = Quad("Grab Bar", _panel, new Vector3(0f, H * 0.5f + 0.018f, 0f), new Vector3(W * 0.55f, 0.022f, 0.012f), BarMaterial).transform;

            _title = Text("Title", new Vector3(-W * 0.5f + 0.018f, H * 0.5f - 0.02f), 0.0042f, TextAnchor.UpperLeft);
            _body = Text("Body", new Vector3(-W * 0.5f + 0.018f, H * 0.5f - 0.06f), 0.0030f, TextAnchor.UpperLeft);
            _shots = Text("Shots", new Vector3(-W * 0.5f + 0.018f, -0.005f), 0.0026f, TextAnchor.UpperLeft);
            _windText = Text("Wind", new Vector3(0.035f, H * 0.5f - 0.02f), 0.0028f, TextAnchor.UpperLeft);

            // The wind arrow: a thin bar with a head, turned to show where the wind blows (seen from above).
            _windArrow = new GameObject("Wind Arrow").transform;
            _windArrow.SetParent(_panel, false);
            _windArrow.localPosition = new Vector3(0.05f, H * 0.5f - 0.06f, -0.006f);
            Quad("Shaft", _windArrow, new Vector3(0f, 0f, 0f), new Vector3(0.004f, 0.03f, 0.002f), BarMaterial);
            var head = Quad("Head", _windArrow, new Vector3(0f, 0.016f, 0f), new Vector3(0.012f, 0.012f, 0.002f), BarMaterial);
            head.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            // The hole map, on the right.
            _map = new Texture2D(MapW, MapH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _px = new Color32[MapW * MapH];
            var mapMat = MapMaterial != null ? new Material(MapMaterial) : null;
            if (mapMat != null) { mapMat.mainTexture = _map; if (mapMat.HasProperty("_BaseMap")) mapMat.SetTexture("_BaseMap", _map); }
            var mapQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            mapQuad.name = "Hole Map";
            Destroy(mapQuad.GetComponent<Collider>());
            mapQuad.transform.SetParent(_panel, false);
            float mh = H - 0.05f, mw = mh * MapW / MapH;
            mapQuad.transform.localPosition = new Vector3(W * 0.5f - 0.014f - mw * 0.5f, -0.012f, -0.006f);
            mapQuad.transform.localScale = new Vector3(mw, mh, 1f);
            // A Quad faces -z by default after LookRotation: flip so its front faces the player.
            mapQuad.transform.localRotation = Quaternion.identity;
            var mr = mapQuad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mapMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Buttons along the bottom.
            var bs = new Vector3(0.058f, 0.034f, 0.02f);
            float by = -H * 0.5f + 0.03f, bx0 = -W * 0.5f + 0.04f;
            if (Menu != null)
            {
                Menu.AddButton(_panel, "Restart", new Vector3(bx0, by, -0.008f), bs, () => { Hole.Restart(); Debug.Log("[DISX] Card: restart"); });
                Menu.AddButton(_panel, "Redo", new Vector3(bx0 + 0.064f, by, -0.008f), bs, () => Hole.Redo());
                _exitLabel = Menu.AddButton(_panel, "Exit", new Vector3(bx0 + 0.128f, by, -0.008f), bs, PressExit);
                TextMesh camLabel = null;
                camLabel = Menu.AddButton(_panel, CamText(), new Vector3(bx0 + 0.192f, by, -0.008f), bs, () =>
                {
                    DiscCam.Mode = DiscCam.Mode == DiscCam.CamMode.Follow ? DiscCam.CamMode.Stay : DiscCam.CamMode.Follow;
                    if (camLabel != null) camLabel.text = CamText();
                    Debug.Log($"[DISX] Card: disc cam {DiscCam.Mode}");
                });
                // Optional calibration, off by default: for rooms too small for a full swing.
                TextMesh powerLabel = null;
                powerLabel = Menu.AddButton(_panel, PowerText(), new Vector3(bx0 + 0.022f, H * 0.5f + 0.024f, -0.008f), new Vector3(0.1f, 0.034f, 0.02f), () =>
                {
                    var hub = DiscGolf.Throwing.ThrowInput.Instance;
                    if (hub == null) return;
                    hub.PowerCalibration = hub.PowerCalibration < 1.25f ? 1.5f : hub.PowerCalibration < 1.75f ? 2f : 1f;
                    if (powerLabel != null) powerLabel.text = PowerText();
                    Debug.Log($"[DISX] Card: throw power x{hub.PowerCalibration:0.0}");
                });
            }

            _gripL = new InputAction("Card grip L", InputActionType.Button, "<XRController>{LeftHand}/gripPressed");
            _gripR = new InputAction("Card grip R", InputActionType.Button, "<XRController>{RightHand}/gripPressed");
            _gripL.Enable(); _gripR.Enable();
            _panel.gameObject.SetActive(false);
        }

        void OnDestroy() { _gripL?.Dispose(); _gripR?.Dispose(); }

        void PressExit()
        {
            if (Time.time < _exitArmedUntil)
            {
                Debug.Log("[DISX] Card: exit");
                Application.Quit();
                return;
            }
            _exitArmedUntil = Time.time + 3f;
            if (_exitLabel != null) _exitLabel.text = "Sure?";
        }

        GameObject Quad(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        TextMesh Text(string name, Vector2 pos, float size, TextAnchor anchor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_panel, false);
            go.transform.localPosition = new Vector3(pos.x, pos.y, -0.006f);
            var tm = go.AddComponent<TextMesh>();
            tm.font = s_Font;
            go.GetComponent<MeshRenderer>().sharedMaterial = s_Font.material;
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = anchor;
            tm.alignment = TextAlignment.Left;
            tm.richText = true;
            tm.color = Color.white;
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
            bool show = Arrival == null || Arrival.Current == ArrivalFlow.Stage.Playing;
            if (_panel.gameObject.activeSelf != show) _panel.gameObject.SetActive(show);
            if (!show) return;

            if (!_placed)
            {
                // Out of the way: front-left of the play direction, a little below the eyes.
                Vector3 fwd = HoleFlow.PlayForward ?? rig.BodyForward;
                Vector3 left = Vector3.Cross(fwd, Vector3.up);
                Vector3 pos = rig.HeadPosition + fwd * 0.55f + left * 0.38f + Vector3.down * 0.28f;
                _panel.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - rig.HeadPosition, Vector3.up));
                _placed = true;
            }

            Move(rig);
            if (Time.time >= _nextDraw) { _nextDraw = Time.time + 0.4f; Refresh(rig); }
            if (_exitLabel != null && Time.time > _exitArmedUntil && _exitLabel.text != "Exit") _exitLabel.text = "Exit";
        }

        // ------------------------------------------------------------------ moving the card

        bool HandPinch(XRHand hand, XRRig rig, out Vector3 at)
        {
            at = default;
            if (!hand.isTracked) return false;
            if (!hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var t) || !hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var i)) return false;
            Vector3 a = rig.ToWorld(t).position, b = rig.ToWorld(i).position;
            at = (a + b) * 0.5f;
            return Vector3.Distance(a, b) < 0.022f;
        }

        bool NearBar(Vector3 p)
        {
            Vector3 l = _bar.InverseTransformPoint(p);
            return Mathf.Abs(l.x) < 0.5f + 0.15f && Mathf.Abs(l.y) < 0.5f + 1.6f && Mathf.Abs(l.z) < 6f; // generous: in bar units
        }

        void Move(XRRig rig)
        {
            var s = Subsystem();
            var grips = new bool[2];
            var points = new Vector3[2];
            if (s != null)
            {
                grips[0] = HandPinch(s.leftHand, rig, out points[0]);
                grips[1] = HandPinch(s.rightHand, rig, out points[1]);
            }
            if (Controllers != null)
                for (int k = 0; k < 2 && k < Controllers.Length; k++)
                {
                    if (grips[k] || Controllers[k] == null) continue;
                    bool g = (k == 0 ? _gripL : _gripR).IsPressed();
                    if (g) { grips[k] = true; points[k] = Controllers[k].position; }
                }

            if (_grabHand >= 0)
            {
                if (!grips[_grabHand]) { _grabHand = -1; Debug.Log("[DISX] Card: placed"); return; }
                Vector3 pos = points[_grabHand] + _grabOffset;
                _panel.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - rig.HeadPosition, Vector3.up));
                return;
            }
            for (int k = 0; k < 2; k++)
                if (grips[k] && NearBar(points[k]))
                {
                    _grabHand = k;
                    _grabOffset = _panel.position - points[k];
                    break;
                }
        }

        // ------------------------------------------------------------------ contents

        void Refresh(XRRig rig)
        {
            int total = 0, totalPar = 0, redos = 0;
            foreach (var kv in Hole.Card) { total += kv.Value.strokes; totalPar += kv.Value.par; redos += kv.Value.redos; }
            string round = Hole.Card.Count == 0 ? "Round: even" : $"Round: {Diff(total - totalPar)} ({total} on par {totalPar}, {Hole.Card.Count} holes)";

            string of = Hole.HolesInRound > 0 ? $"/{Hole.HolesInRound}" : "";
            _title.text = $"<b>{Hole.HoleName}{of}</b>  Par {Hole.Par}";
            string area = string.IsNullOrEmpty(Hole.Area) ? "" : $"<color=#cfe3c4>{Hole.Area}</color>\n";
            string state = Hole.Complete ? $"<b>{HoleFlow.ScoreName(Hole.Strokes, Hole.Par)}</b> in {Hole.Strokes}" : $"Throw {Hole.Strokes + 1}";
            if (Hole.RoundComplete) state = $"<b>Round done: {total} ({Diff(total - totalPar)})</b>";
            _body.text = $"{area}{state}\nTo basket  <b>{Hole.DistanceToBasket:0} m</b>\n{round}";

            var sb = new System.Text.StringBuilder(Hole.RoundComplete ? "Scorecard" : "Throws");
            if (Hole.RoundComplete)
            {
                int n = 0;
                foreach (var kv in Hole.Card)
                {
                    sb.Append(n % 3 == 0 ? "\n" : "   ");
                    int d = kv.Value.strokes - kv.Value.par;
                    string col = d < 0 ? "#9fe39a" : d == 0 ? "#ffffff" : "#ffb08a";
                    sb.Append($"{kv.Key}<color={col}>:{kv.Value.strokes}</color>");
                    n++;
                }
                sb.Append($"\n<color=#bbbbbb>par {totalPar}</color>");
                _shots.text = sb.ToString();
                sb.Clear().Append("");
            }
            else
            {
            if (Hole.ShotDistances.Count == 0) sb.Append("\n<color=#bbbbbb>none yet</color>");
            for (int i = 0; i < Hole.ShotDistances.Count; i++) sb.Append($"\n{i + 1}.  {Hole.ShotDistances[i]:0} m");
            if (Hole.Redos > 0) sb.Append($"\n<color=#ffd27a>Redo x{Hole.Redos} (free)</color>");
            _shots.text = sb.ToString();
            }

            Vector3 wind = DiscFlight.Wind;
            float ws = wind.magnitude;
            _windText.text = ws < 0.3f ? "Calm" : $"Wind\n<b>{ws:0.0} m/s</b>";
            _windArrow.gameObject.SetActive(ws >= 0.3f);
            if (ws >= 0.3f)
            {
                // Card space: up on the card = where you face. Angle of the wind from your facing direction.
                Vector3 fwd = Vector3.ProjectOnPlane(rig.Head.transform.forward, Vector3.up).normalized;
                float a = Vector3.SignedAngle(fwd, wind, Vector3.up);
                _windArrow.localRotation = Quaternion.Euler(0f, 0f, -a);
            }
            DrawMap(rig);
        }

        static string Diff(int d) => d == 0 ? "even" : d > 0 ? $"+{d}" : d.ToString();

        void DrawMap(XRRig rig)
        {
            var course = Hole.CourseRoot;
            if (course == null || Hole.Basket == null) return;
            Vector3 tee = Hole.Tee != null ? course.InverseTransformPoint(Hole.Tee.position) : Vector3.zero;
            Vector3 basket = course.InverseTransformPoint(Hole.Basket.position);
            Vector3 me = course.InverseTransformPoint(rig.HeadPosition);
            // Frame the hole: tee at the bottom, basket near the top, a margin around.
            Vector2 a = new Vector2(tee.x, tee.z), b = new Vector2(basket.x, basket.z);
            float len = Mathf.Max(10f, (b - a).magnitude);
            float scale = (MapH - 22) / len;  // pixels per metre
            Vector2 mid = (a + b) * 0.5f;
            Vector2 P(Vector3 v) => new Vector2((v.x - mid.x) * scale + MapW * 0.5f, (v.z - mid.y) * scale + MapH * 0.5f);

            var grass = new Color32(46, 86, 44, 235);
            for (int i = 0; i < _px.Length; i++) _px[i] = grass;
            // Fairway: a lighter band from tee to basket.
            Line(P(tee), P(basket), new Color32(70, 120, 62, 255), 7);
            if (Hole.Trees != null)
                foreach (var t in Hole.Trees) if (t != null) Dot(P(course.InverseTransformPoint(t.position)), 2.2f, new Color32(20, 52, 26, 255));
            // Throws: from the tee to each lie.
            Vector2 from = P(tee);
            foreach (var lie in Hole.ShotLies) { var to = P(lie); Line(from, to, new Color32(240, 240, 240, 255), 1); Dot(to, 1.6f, new Color32(255, 255, 255, 255)); from = to; }
            Dot(P(tee), 2.5f, new Color32(200, 200, 200, 255));
            Dot(P(basket), 3.2f, new Color32(255, 170, 40, 255));
            Dot(P(me), 3f, new Color32(80, 170, 255, 255));
            _map.SetPixels32(_px);
            _map.Apply(false);
        }

        void Dot(Vector2 c, float r, Color32 col)
        {
            int x0 = Mathf.FloorToInt(c.x - r), x1 = Mathf.CeilToInt(c.x + r), y0 = Mathf.FloorToInt(c.y - r), y1 = Mathf.CeilToInt(c.y + r);
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(MapH - 1, y1); y++)
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(MapW - 1, x1); x++)
                    if ((x - c.x) * (x - c.x) + (y - c.y) * (y - c.y) <= r * r) _px[y * MapW + x] = col;
        }

        void Line(Vector2 a, Vector2 b, Color32 col, int width)
        {
            int steps = Mathf.CeilToInt((b - a).magnitude) + 1;
            for (int s = 0; s <= steps; s++)
            {
                Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                if (width <= 1) { int x = Mathf.RoundToInt(p.x), y = Mathf.RoundToInt(p.y); if (x >= 0 && x < MapW && y >= 0 && y < MapH) _px[y * MapW + x] = col; }
                else Dot(p, width * 0.5f, col);
            }
        }
    }
}
