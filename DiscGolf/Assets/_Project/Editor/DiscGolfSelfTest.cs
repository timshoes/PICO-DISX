using System.Reflection;
using System.Text;
using DiscGolf.Course;
using DiscGolf.Flight;
using DiscGolf.Throwing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Headless check of flight + basket catch: opens the Throw Lab, throws putts at the basket from
    /// a few distances with stepped physics, and logs which speeds are caught, blow through or miss.
    /// Batch: -executeMethod DiscGolf.EditorTools.DiscGolfSelfTest.PuttSweep
    /// </summary>
    public static class DiscGolfSelfTest
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [MenuItem("DiscGolf/Self Test/Putt Sweep")]
        public static void PuttSweep()
        {
            EditorSceneManager.OpenScene(DiscGolfSetup.ScenePath);
            var basket = Object.FindAnyObjectByType<BasketCatch>(FindObjectsInactive.Include);
            var bag = Object.FindAnyObjectByType<DiscBag>(FindObjectsInactive.Include);
            if (basket == null || bag == null) { Debug.LogError("[DISX] Self test: scene is missing the basket or bag"); return; }

            var oldMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            // Ground at the foot of the basket: the course is not generated here, and without it a missed
            // putt falls 40 m to the safety floor.
            var floor = new GameObject("Test Ground").AddComponent<BoxCollider>();
            floor.size = new Vector3(400f, 1f, 400f);
            floor.transform.position = basket.transform.position - Vector3.up * 0.5f;
            Physics.SyncTransforms();
            int caughtTotal = 0;
            var sb = new StringBuilder("[DISX] Putt sweep (putter, Caddie putt loft, released at 1.25 m)\n");
            foreach (float dist in new[] { 1f, 2f, 3f, 6f, 9f })
            {
                sb.Append($"  {dist} m:");
                for (float v = 3f; v <= 14.01f; v += 0.5f)
                {
                    string r = Throw(basket, bag, dist, v, out bool caught);
                    if (caught) caughtTotal++;
                    sb.Append($" {v:0.0}={r}");
                }
                sb.AppendLine();
            }
            // What a quick press in Caddie mode throws: these should all go in.
            sb.Append("  quick press:");
            foreach (float dist in new[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f })
            {
                Vector3 b = basket.transform.position, at = b + new Vector3(0f, 1.25f, -dist), chains = b + Vector3.up * 1.05f;
                float loft = SkyAim.PuttLoft(at, chains), v = SkyAim.PuttSpeed(DiscSpec.StarterBag()[0], at, chains, loft);
                sb.Append($" {dist:0}m {v:0.0}={Throw(basket, bag, dist, v, out _, loft)}");
            }
            sb.AppendLine();
            // A drive straight through the chains should blow through.
            string drive = Throw(basket, bag, 4f, 22f, out bool driveCaught, loft: 3f);
            sb.AppendLine($"  22 m/s smash from 4 m: {drive} (expect not IN)");
            sb.AppendLine($"  caught {caughtTotal} putts");

            // Curve check: which way does a tilted backhand lean and drift?
            foreach (float hyzer in new[] { 30f, -30f })
            {
                var r = Fly(bag, 20f, hyzer, out Vector3 up0);
                sb.AppendLine($"  RHBH midrange 20 m/s hyzer {hyzer:+0;-0}: disc up.x at release {up0.x:+0.00;-0.00} (neg = left side low), lands x {r.x:+0.0;-0.0} z {r.z:0.0}");
            }
            Object.DestroyImmediate(floor.gameObject);
            Physics.simulationMode = oldMode;
            Debug.Log(sb.ToString());
        }

        static string Throw(BasketCatch basket, DiscBag bag, float dist, float speed, out bool caught, float loft = float.NaN)
        {
            Vector3 b = basket.transform.position;
            Vector3 from = b + new Vector3(0f, 1.25f, -dist);
            if (float.IsNaN(loft)) // same rule as CaddieThrowSource putts
                loft = Mathf.Atan2(1.05f - 1.25f, Mathf.Max(dist, 0.3f)) * Mathf.Rad2Deg + Mathf.Clamp(dist * 0.9f, 0f, 9f);
            Vector3 dir = Quaternion.AngleAxis(-loft, Vector3.right) * Vector3.forward;

            var go = Object.Instantiate(bag.DiscTemplate);
            go.SetActive(true);
            var disc = go.GetComponent<DiscFlight>();
            Invoke(disc, "Awake");
            disc.Spec = DiscSpec.StarterBag()[0];
            var release = new ThrowRelease
            {
                Position = from, Velocity = dir * speed, RawVelocity = dir * speed,
                SpinRps = ThrowMath.SpinRps(speed, ThrowType.Putt, true), NoseDegrees = -1f,
                Type = ThrowType.Putt, Source = ThrowInputMode.Caddie,
            };
            disc.Launch(release);
            typeof(BasketCatch).GetMethod("OnThrown", Any).Invoke(basket, new object[] { release, disc });

            caught = false;
            for (int i = 0; i < 400 && disc.IsLoose; i++)
            {
                Invoke(basket, "FixedUpdate");
                if (!disc.IsLoose) break;
                Invoke(disc, "FixedUpdate");
                Physics.Simulate(Time.fixedDeltaTime);
                Invoke(disc, "NoticeTouch");
            }
            caught = disc.InBasket;
            Vector3 p = disc.transform.position;
            float miss = Vector3.ProjectOnPlane(p - b, Vector3.up).magnitude;
            Object.DestroyImmediate(go);
            return caught ? "IN" : (p.z < b.z ? $"short{miss:0.0}" : $"long{miss:0.0}");
        }

        static Vector3 Fly(DiscBag bag, float speed, float hyzer, out Vector3 up0)
        {
            var go = Object.Instantiate(bag.DiscTemplate);
            go.SetActive(true);
            var disc = go.GetComponent<DiscFlight>();
            Invoke(disc, "Awake");
            disc.Spec = DiscSpec.StarterBag()[1];
            Vector3 v = Quaternion.AngleAxis(-8f, Vector3.right) * Vector3.forward * speed;
            disc.Launch(new ThrowRelease
            {
                Position = new Vector3(0f, 1.3f, 0.5f), Velocity = v, RawVelocity = v,
                SpinRps = ThrowMath.SpinRps(speed, ThrowType.Backhand, true), HyzerDegrees = hyzer, NoseDegrees = -1f,
                Type = ThrowType.Backhand, Source = ThrowInputMode.Caddie,
            });
            up0 = disc.transform.up;
            for (int i = 0; i < 600 && disc.IsLoose; i++)
            {
                Invoke(disc, "FixedUpdate");
                Physics.Simulate(Time.fixedDeltaTime);
                Invoke(disc, "NoticeTouch");
            }
            Vector3 p = disc.transform.position;
            Object.DestroyImmediate(go);
            return p;
        }

        static void Invoke(object target, string method) =>
            target.GetType().GetMethod(method, Any)?.Invoke(target, null);
    }
}
