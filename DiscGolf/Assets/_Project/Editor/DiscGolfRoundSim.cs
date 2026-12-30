using System.Reflection;
using System.Text;
using DiscGolf.Course;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using DiscGolf.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Plays whole rounds on generated courses with a simulated player and the real flight and
    /// collisions: drives aimed at the basket with human-sized errors, approach throws, putts, the
    /// water rule. Checks every hole can be finished, nothing gets stuck, and scores land near par.
    /// Batch: -executeMethod DiscGolf.EditorTools.DiscGolfRoundSim.Rounds (DISX_SEEDS="1,5,9")
    /// What this proves: the courses are playable and fair for a steady player. What it cannot:
    /// whether they are fun, or how a real arm will throw on them.
    /// </summary>
    public static class DiscGolfRoundSim
    {
        static int _stuckLogs;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [MenuItem("DiscGolf/Self Test/Round Sim")]
        public static void Rounds()
        {
            EditorSceneManager.OpenScene(DiscGolfSetup.ScenePath);
            var world = Object.FindAnyObjectByType<WorldGenerator>(FindObjectsInactive.Include);
            var basket = Object.FindAnyObjectByType<BasketCatch>(FindObjectsInactive.Include);
            var bag = Object.FindAnyObjectByType<DiscBag>(FindObjectsInactive.Include);
            if (world == null || basket == null || bag == null) { Debug.LogError("[DISX] Round sim: scene is missing the world, basket or bag"); Exit(2); return; }
            foreach (var go in world.gameObject.scene.GetRootGameObjects()) if (go.name == "Course") go.SetActive(true);

            var oldMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            string seedsEnv = System.Environment.GetEnvironmentVariable("DISX_SEEDS");
            var seeds = string.IsNullOrEmpty(seedsEnv) ? new[] { 3, 5, 8, 13 } : System.Array.ConvertAll(seedsEnv.Split(','), int.Parse);
            var sb = new StringBuilder("[DISX] Round sim\n");
            int problems = 0;
            foreach (int seed in seeds)
            {
                world.Recipe = WorldRecipe.Varied(seed);
                world.Course = new CourseRecipe();
                world.GenerateNow();
                Physics.SyncTransforms();
                var rnd = new System.Random(seed);
                Transform space = world.Root;  // course space
                int total = 0, par = 0, water = 0, stuck = 0, relief = 0;
                sb.Append($"  seed {seed}: ");
                foreach (var h in world.Course.Holes)
                {
                    Vector3 B = space.TransformPoint(new Vector3(h.Basket.x, world.HeightAt(h.Basket.x, h.Basket.y), h.Basket.y));
                    basket.transform.position = B;
                    Physics.SyncTransforms();
                    Vector3 lie = space.TransformPoint(new Vector3(h.Tee.x, world.HeightAt(h.Tee.x, h.Tee.y), h.Tee.y));
                    if (System.Environment.GetEnvironmentVariable("DISX_TRACE") == h.Number.ToString())
                    {
                        var prof = new StringBuilder();
                        for (int s = 0; s <= 20; s++) { var q = Vector2.Lerp(h.Tee, h.Basket, s / 20f); prof.Append($"{world.HeightAt(q.x, q.y):0.0} "); }
                        Debug.Log($"[DISX] Trace hole {h.Number} ground along the line: {prof} area {h.Area}");
                    }
                    int strokes = 0;
                    bool holed = false;
                    while (strokes < 12 && !holed)
                    {
                        strokes++;
                        Vector3 to = B - lie; to.y = 0f;
                        float dist = to.magnitude;
                        Vector3 rest = Throw(bag, basket, lie, B, dist, rnd, out holed, out bool settled);
                        if (!settled) { stuck++; problems++; }
                        if (holed) break;
                        Vector3 next = world.PlayableLie(space.InverseTransformPoint(rest), space.InverseTransformPoint(lie), h.Number, out var rule);
                        if (rule == WorldGenerator.LieRule.Water) { strokes++; water++; }
                        if (rule == WorldGenerator.LieRule.Unplayable) relief++;
                        if (System.Environment.GetEnvironmentVariable("DISX_TRACE") == h.Number.ToString()) Debug.Log($"[DISX] Trace hole {h.Number} stroke {strokes}: from {space.InverseTransformPoint(lie)} rest {space.InverseTransformPoint(rest)} rule {rule} next {next} basket {h.Basket}");
                        lie = space.TransformPoint(next);
                    }
                    if (!holed) problems++;
                    total += strokes; par += h.Par;
                    sb.Append($"{h.Number}:{strokes}/{h.Par}{(holed ? "" : "!")} ");
                }
                sb.Append($"= {total} on par {par} ({total - par:+0;-0}), water {water}, relief {relief}, stuck {stuck}\n");
            }
            Physics.simulationMode = oldMode;
            sb.Append(problems == 0 ? "  every hole finished, nothing stuck" : $"  {problems} problems");
            Debug.Log(sb.ToString());
            Exit(problems == 0 ? 0 : 3);
        }

        static void Exit(int code) { if (Application.isBatchMode) EditorApplication.Exit(code); }

        /// <summary>One throw from <paramref name="lie"/> toward the basket: a putt, an approach or a drive.</summary>
        static Vector3 Throw(DiscBag bag, BasketCatch basket, Vector3 lie, Vector3 B, float dist, System.Random rnd, out bool holed, out bool settled)
        {
            float N() => (float)(rnd.NextDouble() * 2.0 - 1.0);
            var bagSpecs = DiscSpec.StarterBag();
            Vector3 from = lie + Vector3.up * 1.25f;
            Vector3 flat = B - lie; flat.y = 0f; flat.Normalize();
            float speed, loft, hyzer = 0f, aimErr;
            ThrowType type;
            DiscSpec spec;
            if (dist < 9f)
            {
                spec = bagSpecs[0]; type = ThrowType.Putt;
                loft = SkyAim.PuttLoft(from, B + Vector3.up * 1.05f);
                speed = SkyAim.PuttSpeed(spec, from, B + Vector3.up * 1.05f, loft) * (1f + 0.05f * N());
                aimErr = 1.2f * N();
            }
            else
            {
                spec = dist < 35f ? bagSpecs[1] : bagSpecs[2];
                type = ThrowType.Backhand;
                // A steady player: aims at the basket, throws for the distance (up to a strong
                // amateur's 60 m), a few degrees off line and a little off speed.
                float want = Mathf.Min(dist, 60f);
                speed = Mathf.Clamp(8.4f + want * 0.21f, 8f, 24f) * (1f + 0.07f * N());
                loft = 9f + 3f * N();
                hyzer = 6f * N();
                aimErr = 4f * N();
            }
            Vector3 dir = Quaternion.AngleAxis(aimErr, Vector3.up) * flat;
            Vector3 axis = Vector3.Cross(Vector3.up, dir);
            dir = Quaternion.AngleAxis(-loft, axis) * dir;

            var go = Object.Instantiate(bag.DiscTemplate);
            go.SetActive(true);
            var disc = go.GetComponent<DiscFlight>();
            Invoke(disc, "Awake");
            disc.Spec = spec;
            var release = new ThrowRelease
            {
                Position = from, Velocity = dir * speed, RawVelocity = dir * speed,
                SpinRps = ThrowMath.SpinRps(speed, type, true), HyzerDegrees = hyzer, NoseDegrees = -1f,
                Type = type, Source = ThrowInputMode.Caddie,
            };
            disc.Launch(release);
            typeof(BasketCatch).GetMethod("OnThrown", Any).Invoke(basket, new object[] { release, disc });
            int steps = 0, still = 0;
            var body = disc.GetComponent<Rigidbody>();
            for (; steps < 1500 && disc.IsLoose; steps++)  // 30 s
            {
                Invoke(basket, "FixedUpdate");
                if (!disc.IsLoose) break;
                Invoke(disc, "FixedUpdate");
                Physics.Simulate(Time.fixedDeltaTime);
                Invoke(disc, "NoticeTouch");
                // Collision messages are not sent outside play mode, so the disc never hears it
                // landed: treat a disc that has stopped as at rest.
                still = body.linearVelocity.magnitude < 0.15f && body.angularVelocity.magnitude < 1f && steps > 20 ? still + 1 : 0;
                if (still > 25) break;
            }
            holed = disc.InBasket;
            settled = !disc.IsLoose || still > 25;
            if (!settled && _stuckLogs++ < 12)
            {
                var rb = disc.GetComponent<Rigidbody>();
                Debug.Log($"[DISX] Sim stuck: {disc.Current} after {steps} steps, v {rb.linearVelocity.magnitude:0.00} m/s, w {rb.angularVelocity.magnitude:0.0}, up.y {disc.transform.up.y:0.00}, at {disc.transform.position}, from {lie}");
            }
            Vector3 p = disc.transform.position;
            // A disc that came to rest up on a rock or under the ground: play it from the ground below.
            if (p.y < lie.y - 30f) p = lie;
            Object.DestroyImmediate(go);
            return p;
        }

        static void Invoke(object target, string method) =>
            target.GetType().GetMethod(method, Any)?.Invoke(target, null);
    }
}
