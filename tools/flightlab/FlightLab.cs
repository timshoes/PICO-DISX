using System.Collections;
using System.Collections.Generic;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiscGolf.Diagnostics
{
    /// <summary>
    /// A flat practice field for trying the flight on a PC with the keyboard: pick a disc, set the
    /// throw, press Space, and read what it did. The discs are the game's own <see cref="DiscFlight"/>
    /// with the game's own physics. Not part of the game: tools/flightlab/make.sh builds it.
    /// Started with "-tour folder", it throws one of each example, saves pictures and quits.
    /// </summary>
    public class FlightLab : MonoBehaviour
    {
        public GameObject DiscTemplate;
        public Camera Cam;
        public Material LineMaterial;

        struct Example { public string Name, Note; public int Disc; public float Speed, Launch, Nose, Hyzer, Wobble; public bool Fore; }

        static readonly Example[] s_Examples =
        {
            new Example { Name = "Flat", Note = "Drifts right, then fades left", Disc = 3, Speed = 26, Launch = 9, Nose = -2 },
            new Example { Name = "Hyzer", Note = "Outside edge down: a steady left curve", Disc = 2, Speed = 24, Launch = 10, Nose = -2, Hyzer = 25 },
            new Example { Name = "Anhyzer", Note = "Outside edge up: curves right", Disc = 1, Speed = 21, Launch = 10, Nose = -2, Hyzer = -18 },
            new Example { Name = "Hyzer flip", Note = "Starts tilted, stands up flat", Disc = 1, Speed = 26, Launch = 8, Nose = -2, Hyzer = 12 },
            new Example { Name = "Nose up", Note = "Climbs, stalls and drops short", Disc = 3, Speed = 24, Launch = 10, Nose = 8 },
            new Example { Name = "Roller", Note = "Steep anhyzer: lands on its edge", Disc = 1, Speed = 21, Launch = 12, Nose = 0, Hyzer = -65 },
            new Example { Name = "Forehand", Note = "Opposite spin: everything mirrored", Disc = 3, Speed = 26, Launch = 9, Nose = -2, Fore = true },
            new Example { Name = "Wobbly", Note = "A bad release: loses distance", Disc = 1, Speed = 22, Launch = 9, Nose = -2, Wobble = 15 },
            new Example { Name = "Putt", Note = "A soft putt", Disc = 0, Speed = 9, Launch = 8, Nose = 0 },
        };

        DiscSpec[] _bag;
        int _disc = 3;
        float _speed = 26, _launch = 9, _nose = -2, _hyzer, _wobble, _aim, _wind;
        bool _fore, _chase;
        string _title = "Flat";
        DiscFlight _live;
        readonly List<DiscFlight> _discs = new List<DiscFlight>();
        readonly List<LineRenderer> _trails = new List<LineRenderer>();
        readonly List<Vector3> _points = new List<Vector3>();
        string[] _result;
        float _right, _high, _air; Vector3 _landing; bool _landed;
        Vector3 _camVel;
        GUIStyle _text, _head, _small, _mark;
        Texture2D _dark;

        float Rpm => Mathf.Clamp(_speed * 40f, 200f, 1320f);

        void Start()
        {
            _bag = DiscSpec.StarterBag();
            Cam.transform.position = Behind;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-tour");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(Tour(args[i + 1]));
        }

        static readonly Vector3 Release = new Vector3(0f, 1.2f, 0f);
        static Vector3 Behind => new Vector3(0f, 2.6f, -6f);

        void Update()
        {
            var k = Keyboard.current;
            if (k != null)
            {
                bool fine = k.shiftKey.isPressed;
                for (int i = 0; i < 4; i++) if (k[Key.Digit1 + i].wasPressedThisFrame) { _disc = i; _title = "Your throw"; }
                for (int i = 0; i < s_Examples.Length; i++) if (k[Key.F1 + i].wasPressedThisFrame) { Load(s_Examples[i]); Throw(); }
                Nudge(k.wKey, k.sKey, ref _speed, 1, 3, 32);
                Nudge(k.upArrowKey, k.downArrowKey, ref _launch, 1, -10, 45);
                Nudge(k.rightArrowKey, k.leftArrowKey, ref _aim, 1, -45, 45);
                Nudge(k.aKey, k.dKey, ref _hyzer, 5, -80, 80);
                Nudge(k.eKey, k.qKey, ref _nose, 1, -15, 25);
                Nudge(k.xKey, k.zKey, ref _wobble, 5, 0, 30);
                Nudge(k.periodKey, k.commaKey, ref _wind, 1, -10, 10);
                if (k.fKey.wasPressedThisFrame) { _fore = !_fore; _title = "Your throw"; }
                if (k.cKey.wasPressedThisFrame) _chase = !_chase;
                if (k.rKey.wasPressedThisFrame) Clear();
                if (k.escapeKey.wasPressedThisFrame) Application.Quit();
                if (k.spaceKey.wasPressedThisFrame) Throw();
            }
            DiscFlight.Wind = new Vector3(0f, 0f, _wind);
        }

        void Nudge(UnityEngine.InputSystem.Controls.KeyControl up, UnityEngine.InputSystem.Controls.KeyControl down, ref float v, float step, float lo, float hi)
        {
            float d = (up.wasPressedThisFrame ? step : 0f) - (down.wasPressedThisFrame ? step : 0f);
            if (d == 0f) return;
            v = Mathf.Clamp(v + d, lo, hi);
            _title = "Your throw";
        }

        void Load(Example e)
        {
            _title = e.Name; _disc = e.Disc; _speed = e.Speed; _launch = e.Launch; _nose = e.Nose; _hyzer = e.Hyzer; _wobble = e.Wobble; _fore = e.Fore; _aim = 0f;
        }

        void Clear()
        {
            foreach (var d in _discs) if (d != null) Destroy(d.gameObject);
            foreach (var t in _trails) if (t != null) Destroy(t.gameObject);
            _discs.Clear(); _trails.Clear(); _live = null; _result = null;
        }

        void Throw()
        {
            var type = _fore ? ThrowType.Forehand : ThrowType.Backhand;
            Vector3 v = Quaternion.Euler(-_launch, _aim, 0f) * Vector3.forward * _speed;
            var r = new ThrowRelease
            {
                Position = Release, Velocity = v, RawVelocity = v, Type = type, Source = ThrowInputMode.Caddie,
                SpinRps = Rpm / 60f * ThrowMath.SpinSign(type, true), HyzerDegrees = _hyzer, NoseDegrees = _nose, WobbleDegrees = _wobble,
            };
            var go = Instantiate(DiscTemplate, Release, Quaternion.identity);
            go.name = _bag[_disc].Name;
            go.SetActive(true);
            _live = go.GetComponent<DiscFlight>();
            _live.Spec = _bag[_disc];
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>())
                if (mr.name == "Body") mr.material.color = _bag[_disc].Color;
            _live.Launch(r);
            _discs.Add(_live);
            var line = new GameObject("Trail").AddComponent<LineRenderer>();
            line.sharedMaterial = LineMaterial;
            line.widthMultiplier = 0.16f;
            line.startColor = line.endColor = _bag[_disc].Color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trails.Add(line);
            if (_trails.Count > 6) { Destroy(_trails[0].gameObject); _trails.RemoveAt(0); if (_discs[0] != null) Destroy(_discs[0].gameObject); _discs.RemoveAt(0); }
            _points.Clear(); _points.Add(r.Position);
            _right = 0f; _high = r.Position.y; _landed = false; _air = 0f;
            Report();
        }

        void FixedUpdate()
        {
            if (_live == null || _trails.Count == 0) return;
            if (_live.IsLoose)
            {
                Vector3 p = _live.transform.position;
                if ((p - _points[_points.Count - 1]).sqrMagnitude > 0.04f)
                {
                    _points.Add(p);
                    var line = _trails[_trails.Count - 1];
                    line.positionCount = _points.Count;
                    line.SetPositions(_points.ToArray());
                }
                if (_live.Current == DiscFlight.State.Flying) { _high = Mathf.Max(_high, p.y); _landing = p; _air = _live.FlightTime; float s = _fore ? -1f : 1f; _right = Mathf.Max(_right, p.x * s); }
                else _landed = true;
            }
            Report();
        }

        void Report()
        {
            if (_live == null) return;
            float side = _landing.x, hand = _live.Release.Type == ThrowType.Forehand ? -1f : 1f;
            var rest = _live.transform.position;
            float carry = new Vector2(_landing.x, _landing.z).magnitude, total = new Vector2(rest.x, rest.z).magnitude;
            var r = _live.Release;
            _result = new[]
            {
                $"{_title}: {_live.Spec.Name}, {(r.Type == ThrowType.Forehand ? "forehand" : "backhand")}",
                $"Speed at release   {r.Speed:0} m/s ({r.Speed * 2.237f:0} mph)",
                $"Spin   {Mathf.Abs(r.SpinRps) * 60f:0} rpm",
                _landed ? $"Flew   {carry:0} m ({carry * 3.281f:0} ft) in {_air:0.0} s" : $"Flying   {total:0} m",
                _landed ? $"Stopped at   {total:0} m ({total * 3.281f:0} ft)" : "",
                $"Highest point   {_high:0.0} m",
                _right > 0.3f && (!_landed || Mathf.Abs(side) < _right - 0.3f || side * hand < 0f) ? $"Turned   {_right:0.0} m to the {(hand < 0 ? "left" : "right")}{(_landed ? " first" : " so far")}" : "",
                _landed ? $"Came down   {Mathf.Abs(side):0.0} m {(side < 0 ? "left" : "right")} of the line" : "",
            };
        }

        void LateUpdate()
        {
            Vector3 want = Behind, look = new Vector3(0f, 2f, 40f);
            if (_chase && _live != null && _live.Current != DiscFlight.State.Held)
            {
                Vector3 p = _live.transform.position;
                want = new Vector3(p.x * 0.6f, Mathf.Max(p.y * 0.6f, 0f) + 3.2f, Mathf.Max(-6f, p.z - 13f));
                look = p;
            }
            // Drawn larger with distance (up to 5 times), or it would be a few pixels. The physics is unchanged.
            foreach (var d in _discs)
                if (d != null && d.Visual != null)
                    d.Visual.localScale = Vector3.one * Mathf.Clamp(Vector3.Distance(Cam.transform.position, d.transform.position) / 9f, 1f, 5f);
            Cam.transform.position = Vector3.SmoothDamp(Cam.transform.position, want, ref _camVel, 0.35f);
            var rot = Quaternion.LookRotation(look - Cam.transform.position);
            Cam.transform.rotation = Quaternion.Slerp(Cam.transform.rotation, rot, 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        IEnumerator Tour(string folder)
        {
            System.IO.Directory.CreateDirectory(folder);
            yield return new WaitForSeconds(1f);
            var log = new System.Text.StringBuilder();
            for (int i = 0; i < s_Examples.Length; i++)
            {
                _chase = i % 2 == 0;
                Clear(); Load(s_Examples[i]); Throw();
                float t = 0f; bool shot = false;
                while (_live.IsLoose && t < 20f)
                {
                    t += Time.deltaTime;
                    if (!shot && t > 1.5f) { shot = true; ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, $"{i + 1}-{_title}-air.png")); }
                    yield return null;
                }
                yield return new WaitForSeconds(0.6f);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, $"{i + 1}-{_title}.png"));
                log.AppendLine(string.Join(" | ", _result));
                yield return new WaitForSeconds(0.3f);
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "tour.txt"), log.ToString());
            Application.Quit();
        }

        void OnGUI()
        {
            float k = Screen.height / 900f;
            if (_text == null)
            {
                _dark = new Texture2D(1, 1); _dark.SetPixel(0, 0, new Color(0.04f, 0.07f, 0.09f, 0.82f)); _dark.Apply();
                _text = new GUIStyle { fontSize = 19, normal = { textColor = Color.white } };
                _small = new GUIStyle { fontSize = 17, normal = { textColor = new Color(0.8f, 0.88f, 0.9f) } };
                _head = new GUIStyle { fontSize = 24, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.85f, 0.4f) } };
                _mark = new GUIStyle { fontSize = 16, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            }
            float lastY = float.MaxValue;
            for (int d = 20; d <= 140; d += 20)
            {
                Vector3 s = Cam.WorldToScreenPoint(new Vector3(16f, 0.4f, d));
                float sy = Screen.height - s.y;
                if (s.z < 6f || lastY - sy < 24f || s.x < 520f * k || s.x > Screen.width - 480f * k) continue;
                lastY = sy;
                GUI.Label(new Rect(s.x - 60, sy - 12, 120, 24), $"{d} m", _mark);
            }
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            float w = Screen.width / k;

            Box(16, 16, 430, 330);
            float y = 26;
            Line(ref y, "Your throw", _head, 32);
            Row(ref y, "Disc   1 2 3 4", $"{_bag[_disc].Name}  {_bag[_disc].FlightNumbers}");
            Row(ref y, "Speed   W S", $"{_speed:0} m/s  ({_speed * 2.237f:0} mph)");
            Row(ref y, "Height   up down", $"{_launch:0}° {(_launch < 0 ? "down" : "up")}");
            Row(ref y, "Aim   left right", _aim == 0 ? "straight" : $"{Mathf.Abs(_aim):0}° {(_aim < 0 ? "left" : "right")}");
            Row(ref y, "Tilt   A D", _hyzer == 0 ? "flat" : $"{Mathf.Abs(_hyzer):0}° {(_hyzer > 0 ? "hyzer" : "anhyzer")}");
            Row(ref y, "Nose   Q E", _nose == 0 ? "level" : $"{Mathf.Abs(_nose):0}° {(_nose < 0 ? "down" : "up")}");
            Row(ref y, "Wobble   Z X", _wobble == 0 ? "clean" : $"{_wobble:0}°");
            Row(ref y, "Hand   F", _fore ? "forehand" : "backhand");
            Row(ref y, "Wind   , .", _wind == 0 ? "calm" : $"{Mathf.Abs(_wind):0} m/s {(_wind < 0 ? "in your face" : "behind you")}");
            y += 6;
            Line(ref y, "SPACE throws     C camera     R clear     Esc quit", _small, 26);

            float ey = 362;
            Box(16, ey - 6, 430, 26 * s_Examples.Length + 48);
            Line(ref ey, "Examples: press a key", _head, 34);
            for (int i = 0; i < s_Examples.Length; i++) Line(ref ey, $"F{i + 1}  {s_Examples[i].Name}. {s_Examples[i].Note}", _small, 26);

            if (_result != null)
            {
                Box(w - 416, 16, 400, 262);
                float ry = 26;
                for (int i = 0; i < _result.Length; i++)
                    if (_result[i].Length > 0) { GUI.Label(new Rect(w - 400, ry, 380, 30), _result[i], i == 0 ? _small : _text); ry += 30; }
            }
            Map(w - 416, 290, 400, 590);
        }

        /// <summary>The throw from above, to scale: this shows the curve that the camera flattens.</summary>
        void Map(float x, float y, float w, float h)
        {
            Box(x, y, w, h);
            GUI.Label(new Rect(x + 14, y + 8, 300, 26), "From above", _head);
            float scale = (h - 70f) / 120f, cx = x + w * 0.5f, by = y + h - 18f;
            for (int d = 0; d <= 120; d += 20)
            {
                float ly = by - d * scale;
                Dot(new Rect(x + 60, ly, w - 80, 1f), new Color(1f, 1f, 1f, 0.22f));
                GUI.Label(new Rect(x + 14, ly - 11, 60, 24), $"{d} m", _small);
            }
            Dot(new Rect(cx, by - 120 * scale, 1f, 120 * scale), new Color(1f, 1f, 1f, 0.35f));
            foreach (var line in _trails)
            {
                int n = line.positionCount;
                bool now = line == _trails[_trails.Count - 1];
                var c = line.startColor; c.a = now ? 1f : 0.35f;
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = line.GetPosition(i);
                    float px = cx + p.x * scale, py = by - p.z * scale;
                    if (px > x + 60 && px < x + w - 8 && py > y + 36) Dot(new Rect(px - 2, py - 2, 4, 4), c);
                }
            }
        }

        void Dot(Rect r, Color c)
        {
            GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white;
        }

        void Box(float x, float y, float w, float h) => GUI.DrawTexture(new Rect(x, y, w, h), _dark);
        void Line(ref float y, string s, GUIStyle st, float h) { GUI.Label(new Rect(30, y, 400, h), s, st); y += h; }
        void Row(ref float y, string key, string value) { GUI.Label(new Rect(30, y, 160, 26), key, _small); GUI.Label(new Rect(190, y, 250, 26), value, _text); y += 27; }
    }
}
