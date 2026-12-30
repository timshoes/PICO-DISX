using System.IO;
using System.Text;
using DiscGolf.Flight;
using UnityEditor;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// The flight physics in the Editor: makes the disc assets and runs the flight tests. Batch methods:
    /// Assets, Run. The keyboard practice field for a PC is in tools/flightlab.
    /// </summary>
    public static class DiscGolfFlightTest
    {
        const string DiscsDir = "Assets/_Project/Resources/Discs";

        /// <summary>Makes any missing disc asset. Existing ones are left alone, so hand tuning is kept.</summary>
        [MenuItem("DiscGolf/Flight/Create missing disc assets")]
        public static void Assets()
        {
            Directory.CreateDirectory(DiscsDir);
            foreach (var spec in DiscSpec.StarterBag())
            {
                string path = $"{DiscsDir}/{spec.Name}.asset";
                if (AssetDatabase.LoadAssetAtPath<DiscModel>(path) != null) continue;
                var m = ScriptableObject.CreateInstance<DiscModel>();
                m.Speed = spec.Speed; m.Glide = spec.Glide; m.Turn = spec.Turn; m.Fade = spec.Fade;
                m.Aero = DiscModel.BuiltIn(spec.Name, spec.Speed);
                m.Sources = "Published golf-disc value: " + (spec.Name == "Midrange" ? "spin inertia (Koch et al. 2024, Discraft Buzzz)." : "none.") +
                    "\nEstimated from Frisbee data (Hummel 2003) and theory: lift slope, drag slope, tilt inertia, both dampings, size and other spin inertias." +
                    "\nTuned to the flight numbers and known distances: Lift 0, Drag 0 and the three pitching moment numbers." +
                    "\nThe full account is in Scripts/Flight/DiscAero.cs.";
                AssetDatabase.CreateAsset(m, path);
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem("DiscGolf/Flight/Run flight tests")]
        public static void Run()
        {
            Assets();
            var log = new StringBuilder("[DISX] Flight tests\n");
            // Test the assets the game really flies with.
            var specs = DiscSpec.StarterBag();
            bool ok = FlightModelTests.RunAll(log, System.Array.ConvertAll(specs, s => AssetDatabase.LoadAssetAtPath<DiscModel>($"{DiscsDir}/{s.Name}.asset").Aero));
            foreach (var spec in DiscSpec.StarterBag())
            {
                var asset = AssetDatabase.LoadAssetAtPath<DiscModel>($"{DiscsDir}/{spec.Name}.asset");
                bool same = asset != null && JsonUtility.ToJson(asset.Aero) == JsonUtility.ToJson(DiscModel.BuiltIn(spec.Name, spec.Speed));
                log.AppendLine($"  {(same ? "PASS" : "NOTE")}  {spec.Name} asset {(same ? "has the built-in numbers" : "has been tuned away from the built-in numbers")}");
                ok &= asset != null;
            }
            if (ok) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 3);
        }

    }
}
