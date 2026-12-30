using System;
using System.IO;
using System.Text;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using UnityEditor;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Plays recorded throws (see <see cref="ThrowRecorder"/>) through today's release logic and flight,
    /// and lists what was measured in the headset next to what the code would do now.
    /// Copy them off the headset first:
    ///   adb pull /sdcard/Android/data/com.ruscellaimmersive.picodisx/files/throws Builds/Throws
    /// Batch: DISX_THROWS=folder, -executeMethod DiscGolf.EditorTools.DiscGolfReplay.Run
    /// </summary>
    public static class DiscGolfReplay
    {
        [MenuItem("DiscGolf/Replay recorded throws")]
        public static void Run()
        {
            string folder = Environment.GetEnvironmentVariable("DISX_THROWS");
            if (string.IsNullOrEmpty(folder)) folder = Path.Combine(Application.dataPath, "../../Builds/Throws");
            var sb = new StringBuilder($"[DISX] Replay of {folder}\n");
            int n = 0;
            if (Directory.Exists(folder))
            {
                var files = Directory.GetFiles(folder, "throw-*.json");
                Array.Sort(files, StringComparer.Ordinal);
                foreach (var f in files) { sb.AppendLine(One(JsonUtility.FromJson<ThrowRecorder.Record>(File.ReadAllText(f)))); n++; }
            }
            sb.Append($"  {n} throws");
            Debug.Log(sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static string One(ThrowRecorder.Record rec)
        {
            var judge = new ReleaseJudge();
            if (rec.Source == "Hands") { judge.FitHalf = 0.045f; judge.LostSpeed = 5f; }
            if (rec.Samples.Count == 0) return $"  {rec.When}: no samples ({rec.Problem})";
            judge.Begin(rec.Samples[0].T - 1.0);
            foreach (var s in rec.Samples) judge.Add(s, rec.BodyForward);
            var d = judge.Step(rec.Noticed, true, true, rec.BodyForward);
            string then = rec.Problem.Length > 0 ? "refused: " + rec.Problem.Replace("\n", " ") : $"{rec.Velocity.magnitude:0.0} m/s, went {rec.Distance:0} m";
            string now = d.Ok ? $"{d.Velocity.magnitude:0.0} m/s, {Vector3.Angle(d.Velocity, rec.Velocity):0}° apart, fingers {d.LateBy * 1000f:0} ms after the fastest point, fit {d.FitError * 1000f:0.0} mm" : "refused: " + d.Problem;
            var spec = Array.Find(DiscSpec.StarterBag(), x => x.Name == rec.Disc);
            if (d.Ok && spec != null && rec.Problem.Length == 0)
            {
                var r = new ThrowRelease { Position = d.Position, Velocity = d.Velocity, RawVelocity = d.Velocity, SpinRps = rec.SpinRps, HyzerDegrees = rec.HyzerDegrees, NoseDegrees = rec.NoseDegrees };
                now += $", would fly {SkyAim.Carry(spec, r, d.Position.y - 1.2f):0} m in calm air";
            }
            return $"  {rec.When} {rec.Source} {rec.Disc}: then {then} | now {now}";
        }
    }
}
