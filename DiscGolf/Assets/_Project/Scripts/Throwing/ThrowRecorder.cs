using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using DiscGolf.Flight;
using UnityEngine;

namespace DiscGolf.Throwing
{
    /// <summary>
    /// Keeps the raw hand movement of every tracked throw as a small file on the headset, so a throw
    /// that felt wrong can be played back in the editor (DiscGolf > Replay recorded throws).
    /// Files stay on the device: persistentDataPath/throws, the newest <see cref="Keep"/> only.
    /// </summary>
    public static class ThrowRecorder
    {
        public const int Keep = 300;
        public static bool Enabled = true;
        public static string Folder => Path.Combine(Application.persistentDataPath, "throws");

        [Serializable]
        public class Record
        {
            public int Version = 1;
            public string When, Device, Source, Disc, Problem;
            public bool RightHanded;
            public Vector3 BodyForward;
            public double Released, Opened, Noticed;
            public Vector3 Velocity, Position, DiscUp, Turn;
            public float SpinRps, HyzerDegrees, NoseDegrees, WobbleDegrees;
            /// <summary>Flat distance flown and rolled (m), -1 while unknown.</summary>
            public float Distance = -1f;
            public List<HandTrack.Sample> Samples = new List<HandTrack.Sample>();
        }

        public static void Save(HandTrack track, ReleaseJudge.Decision d, ThrowRelease r, DiscFlight disc, ThrowInputMode source,
            bool rightHanded, Vector3 bodyForward, string problem)
        {
            if (!Enabled) return;
            var rec = new Record
            {
                When = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"),
                Device = SystemInfo.deviceModel, Source = source.ToString(),
                Disc = disc != null && disc.Spec != null ? disc.Spec.Name : "", Problem = problem ?? "",
                RightHanded = rightHanded, BodyForward = bodyForward,
                Released = d.Time, Opened = d.Opened, Noticed = d.Noticed,
                Velocity = d.Velocity, Position = d.Position, DiscUp = d.DiscUp, Turn = d.Turn,
                SpinRps = r.SpinRps, HyzerDegrees = r.HyzerDegrees, NoseDegrees = r.NoseDegrees, WobbleDegrees = r.WobbleDegrees,
            };
            rec.Samples.AddRange(track.Samples);
            Write(rec);
            if (disc == null || rec.Problem.Length > 0) return;
            void Landed(DiscFlight f) { f.Landed -= Landed; rec.Distance = f.HorizontalDistance; Write(rec); }
            disc.Landed += Landed;
        }

        static void Write(Record rec)
        {
            string folder = Folder, path = Path.Combine(folder, "throw-" + rec.When + ".json"), text = JsonUtility.ToJson(rec);
            Task.Run(() =>
            {
                try
                {
                    lock (s_Lock)
                    {
                        Directory.CreateDirectory(folder);
                        File.WriteAllText(path, text);
                        var files = Directory.GetFiles(folder, "throw-*.json");
                        if (files.Length <= Keep) return;
                        Array.Sort(files, StringComparer.Ordinal);
                        for (int i = 0; i < files.Length - Keep; i++) File.Delete(files[i]);
                    }
                }
                catch (Exception e) { Debug.LogWarning("[DISX] Throw not recorded: " + e.Message); }
            });
        }

        static readonly object s_Lock = new object();
    }
}
