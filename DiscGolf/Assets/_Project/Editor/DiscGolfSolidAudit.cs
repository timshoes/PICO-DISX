using System.Collections.Generic;
using System.Linq;
using System.Text;
using DiscGolf.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Finds things that look solid but have no collider near the holes (a disc would pass through
    /// them and the player could stand inside them). Counts by object name, per seed.
    /// Batch: -executeMethod DiscGolf.EditorTools.DiscGolfSolidAudit.Audit (DISX_SEEDS="1,5,9")
    /// </summary>
    public static class DiscGolfSolidAudit
    {
        static readonly string[] Soft = { "Leaves", "Grass", "Flower", "Water", "Pool", "River", "Mist", "Rainbow", "Shaft", "Sky", "Cloud",
                                          "Fern", "Shrub", "Undergrowth", "Needle", "Crown", "Foliage", "Pollen", "Path", "Trail", "Ribbon", "Horizon",
                                          "Far ", "Distant", "Falls Sheet", "Fall Water", "Spray", "Reflection", "Label", "Bird", "Butterfly", "Squirrel", "Rabbit", "Card", "Shadow" };

        [MenuItem("DiscGolf/Self Test/Solid Audit")]
        public static void Audit()
        {
            EditorSceneManager.OpenScene(DiscGolfSetup.ScenePath);
            var world = Object.FindAnyObjectByType<WorldGenerator>(FindObjectsInactive.Include);
            string seedsEnv = System.Environment.GetEnvironmentVariable("DISX_SEEDS");
            var seeds = string.IsNullOrEmpty(seedsEnv) ? new[] { 1, 5, 9 } : System.Array.ConvertAll(seedsEnv.Split(','), int.Parse);
            var sb = new StringBuilder("[DISX] Solid audit\n");
            foreach (int seed in seeds)
            {
                world.Recipe = WorldRecipe.Varied(seed);
                world.Course = new CourseRecipe();
                world.GenerateNow();
                var counts = new Dictionary<string, (int n, float maxH)>();
                foreach (var r in world.Root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!r.enabled) continue;
                    string name = r.gameObject.name;
                    if (Soft.Any(s => name.Contains(s))) continue;
                    if (r.GetComponent<Collider>() != null || r.GetComponentInParent<Collider>() != null) continue;
                    var b = r.bounds;
                    float h = b.size.y;
                    if (h < 0.6f) continue;   // pebbles and low stones don't matter
                    // Within 40 m of a hole's line, in course space.
                    Vector3 c = world.Root.InverseTransformPoint(b.center);
                    float reach = Mathf.Max(b.extents.x, b.extents.z);
                    bool near = world.Course.Holes.Any(hr => CourseRecipe.DistanceToFairway(hr, c.x, c.z, out _) < 40f + reach);
                    if (!near) continue;
                    string key = System.Text.RegularExpressions.Regex.Replace(name, @"\s*\d+$", "");
                    counts.TryGetValue(key, out var e);
                    counts[key] = (e.n + 1, Mathf.Max(e.maxH, h));
                }
                sb.Append($"  seed {seed}: ");
                foreach (var kv in counts.OrderByDescending(k => k.Value.n)) sb.Append($"{kv.Key} x{kv.Value.n} (up to {kv.Value.maxH:0.0} m); ");
                sb.Append('\n');
            }
            Debug.Log(sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
