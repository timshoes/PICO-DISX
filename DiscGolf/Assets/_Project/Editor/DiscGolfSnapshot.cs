using System.IO;
using DiscGolf.Platform;
using DiscGolf.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Batch: -executeMethod DiscGolf.EditorTools.DiscGolfSnapshot.Shots
    /// Renders the course to PNGs so the look can be checked without a headset, as a headset of a
    /// chosen tier would build and light it.
    ///   DISX_TIER   Light, Full (default) or Ultra: the world's detail and the shadow distance.
    ///   DISX_SEEDS  comma-separated seeds, default 1,5,9 (DISX_SEED also works for one seed).
    ///   DISX_HOLES  only these holes' tee and above views, e.g. "34".
    /// Output: Builds/Snapshots/&lt;tier&gt;/seed&lt;N&gt;/: every hole from its tee and from above, the course
    /// map, the valley views, and views a player sees standing still: at their feet, at a pool edge,
    /// up a redwood, toward the sun and away from it. The room opening is drawn once per run.
    /// </summary>
    public static class DiscGolfSnapshot
    {
        const int W = 1600, H = 900;

        public static void Shots()
        {
            var scene = EditorSceneManager.OpenScene(DiscGolfSetup.ScenePath);
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "Course" || go.name == "Sky Dome") go.SetActive(true);
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds/Snapshots"));
            Directory.CreateDirectory(root);

            var camGo = new GameObject("Snapshot Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 3500f; cam.fieldOfView = 75f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            // As in the game: the old stand-alone obstacle pines give way to the course, the test panel
            // starts hidden, and hands show only when tracked.
            foreach (var hf in Object.FindObjectsByType<DiscGolf.Course.HoleFlow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (hf.Trees != null) foreach (var t in hf.Trees) if (t != null) t.gameObject.SetActive(false);
            foreach (var d in Object.FindObjectsByType<DiscGolf.Diagnostics.EmulatorDiagnostics>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (d.Panel != null) d.Panel.gameObject.SetActive(false);
            foreach (var ho in Object.FindObjectsByType<DiscGolf.Core.HandOutline>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (r.sharedMaterial != null && (r.sharedMaterial == ho.HandMaterial || r.sharedMaterial == ho.SelectMaterial)) r.enabled = false;
            var sky = GameObject.Find("Sky Dome");
            var world = Object.FindAnyObjectByType<WorldGenerator>();

            var tier = DeviceQuality.Tier.Full;
            System.Enum.TryParse(System.Environment.GetEnvironmentVariable("DISX_TIER") ?? "Full", true, out tier);
            string seeds = System.Environment.GetEnvironmentVariable("DISX_SEEDS") ?? System.Environment.GetEnvironmentVariable("DISX_SEED") ?? "1,5,9";
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float oldShadow = urp != null ? urp.shadowDistance : 0f, oldScale = urp != null ? urp.renderScale : 1f;
            int oldCascades = urp != null ? urp.shadowCascadeCount : 1, oldRes = urp != null ? urp.mainLightShadowmapResolution : 1024;
            float oldSplit = urp != null ? urp.cascade2Split : 0.25f, oldBorder = urp != null ? urp.cascadeBorder : 0.2f;
            DeviceQuality.Forced = tier;
            try
            {
                bool first = true;
                foreach (var part in seeds.Split(','))
                {
                    if (!int.TryParse(part.Trim(), out int seed)) continue;
                    string dir = Path.Combine(root, tier.ToString(), "seed" + seed);
                    Directory.CreateDirectory(dir);
                    ShotsFor(world, sky, cam, seed, tier, dir, first);
                    first = false;
                }
            }
            finally
            {
                DeviceQuality.Forced = null;
                if (urp != null) { urp.shadowDistance = oldShadow; urp.renderScale = oldScale; urp.shadowCascadeCount = oldCascades; urp.mainLightShadowmapResolution = oldRes; urp.cascade2Split = oldSplit; urp.cascadeBorder = oldBorder; }
                Object.DestroyImmediate(camGo);
            }
        }

        static void ShotsFor(WorldGenerator world, GameObject sky, Camera cam, int seed, DeviceQuality.Tier tier, string dir, bool withRoom)
        {
            float.TryParse(System.Environment.GetEnvironmentVariable("DISX_DEBUG") ?? "0", out float dbg);
            Shader.SetGlobalFloat("_DisxDebug", dbg);
            if (world != null)
            {
                world.Recipe = seed == 1 ? WorldRecipe.Valley(1) : WorldRecipe.Varied(seed);
                DeviceQuality.ApplyWorld(world, tier);
                DeviceQuality.ApplyRendering(tier);
                world.GenerateNow();
                Debug.Log($"[DISX] Snapshot: seed {seed}, {tier} tier, cell {world.CellSize} m, built in {world.LastBuildSeconds:0.0} s");
            }
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials)
                    if (m == null || m.shader == null || !m.shader.isSupported || m.shader.name.Contains("Error"))
                        Debug.Log("[DISX] Snapshot: broken material on " + r.name + ": " + (m == null ? "none" : m.name + " / " + (m.shader != null ? m.shader.name : "no shader")));

            void Shot(string name, Vector3 pos, Vector3 euler)
            {
                cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
                if (sky != null) sky.transform.position = pos;
                var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                RenderTexture.active = null;
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
                Debug.Log($"[DISX] Snapshot seed{seed}/{name}");
            }
            // A warm-up frame first. In the batch-mode editor the first frame drawn after the world is
            // built reads the materials' own values (colour gain, cutoff, haze) as zero, so foliage and
            // the solid pines come out black; one frame later they are there. (This was the "material
            // float read as zero on the GPU" that the foliage shader once worked around with a constant.)
            {
                var warm = new RenderTexture(64, 64, 24);
                cam.targetTexture = warm; cam.Render(); cam.targetTexture = null;
                Object.DestroyImmediate(warm);
            }
            float Ground(Vector2 p) => world != null ? world.HeightAt(p.x, p.y) : 0f;
            float Yaw(Vector2 d) => Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;

            string only = System.Environment.GetEnvironmentVariable("DISX_HOLES");
            if (world != null && world.Course != null)
            {
                var basketT = GameObject.Find("Basket")?.transform;
                foreach (var h in world.Course.Holes)
                {
                    if (!string.IsNullOrEmpty(only) && !only.Contains(h.Number.ToString())) continue;
                    Vector2 d = h.Direction;
                    Vector2 eye2 = h.Tee - d * 2f;
                    var eye = new Vector3(eye2.x, Ground(eye2) + 1.65f, eye2.y);
                    if (basketT != null) basketT.localPosition = new Vector3(h.Basket.x, Ground(h.Basket), h.Basket.y);
                    Shot($"hole{h.Number}-tee", eye, new Vector3(4f, Yaw(d), 0f));
                    Vector2 mid = Vector2.Lerp(h.Tee, h.Basket, 0.5f) - d * 30f + new Vector2(d.y, -d.x) * 22f;
                    Shot($"hole{h.Number}-above", new Vector3(mid.x, Ground(mid) + 26f, mid.y), new Vector3(30f, Yaw(d) - 25f, 0f));
                }
                Vector2 c = Vector2.zero; foreach (var h in world.Course.Holes) c += (h.Tee + h.Basket) * 0.5f; c /= world.Course.Holes.Count;
                Shot("course-map", new Vector3(c.x, 620f, c.y), new Vector3(90f, 0f, 0f));

                var h1 = world.Course.Holes[0];
                // At your feet: standing on the first fairway, looking down and a little ahead.
                Vector2 feet = Vector2.Lerp(h1.Tee, h1.Basket, 0.3f);
                Shot("feet", new Vector3(feet.x, Ground(feet) + 1.65f, feet.y), new Vector3(62f, Yaw(h1.Direction) + 20f, 0f));
                // A birdie and a par celebration, seen from 25 m back along the hole, 1.2 s in.
                {
                    var flow = Object.FindAnyObjectByType<DiscGolf.Course.HoleFlow>(FindObjectsInactive.Include);
                    if (flow != null)
                    {
                        var cel = flow.GetComponent<DiscGolf.Course.Celebration>();
                        if (cel == null) cel = flow.gameObject.AddComponent<DiscGolf.Course.Celebration>();
                        Vector3 bw = basketT != null ? basketT.position : new Vector3(h1.Basket.x, Ground(h1.Basket), h1.Basket.y);
                        if (basketT != null) { basketT.localPosition = new Vector3(h1.Basket.x, Ground(h1.Basket), h1.Basket.y); bw = basketT.position; }
                        Vector2 from = h1.Basket - h1.Direction * 25f;
                        var ceye = new Vector3(from.x, Ground(from) + 1.65f, from.y);
                        void Celebrate(string name, int strokes, Vector3 at, Vector3 euler)
                        {
                            cam.transform.SetPositionAndRotation(at, Quaternion.Euler(euler));
                            cel.StageForPicture(bw, strokes, h1.Par, cam.transform, 1.2f);
                            Shot(name, at, euler);
                        }
                        Celebrate("celebration-birdie", h1.Par - 1, ceye, new Vector3(-12f, Yaw(h1.Direction), 0f));
                        Celebrate("celebration-par", h1.Par, ceye, new Vector3(-8f, Yaw(h1.Direction), 0f));
                        // A tap-in: standing 0.75 m short of the basket, looking past it.
                        Vector2 tap = h1.Basket - h1.Direction * 0.75f;
                        Celebrate("celebration-tapin", h1.Par, new Vector3(tap.x, Ground(tap) + 1.65f, tap.y), new Vector3(5f, Yaw(h1.Direction), 0f));
                        foreach (var n in new[] { "Celebration Sparks", "Celebration Word" }) { var g = GameObject.Find(n); if (g != null) Object.DestroyImmediate(g); }
                    }
                }
                // The animals, staged in front of the camera (in play they come and go, rarely).
                {
                    // Stand somewhere clear: never inside a rock (the first try stood inside a lane arch).
                    Vector2 lw = Vector2.Lerp(h1.Tee, h1.Basket, 0.3f);
                    for (float tryAt = 0.3f; tryAt < 0.7f; tryAt += 0.05f)
                    {
                        lw = Vector2.Lerp(h1.Tee, h1.Basket, tryAt);
                        if (!Physics.CheckSphere(new Vector3(lw.x, Ground(lw) + 3f, lw.y), 2.5f)) break;
                    }
                    var leye = new Vector3(lw.x, Ground(lw) + 1.65f, lw.y);
                    var lrot = Quaternion.Euler(14f, Yaw(h1.Direction) - 10f, 0f);
                    world.StageLifeForPicture(leye, lrot * Vector3.forward, true);
                    Shot("wildlife", leye, lrot.eulerAngles);
                    world.StageLifeForPicture(leye, lrot * Vector3.forward, false);
                }
                // At a pool edge, eye level, looking across the water.
                if (FindShore(world, out Vector2 shore, out Vector2 across))
                    Shot("pool-edge", new Vector3(shore.x, Ground(shore) + 1.65f, shore.y), new Vector3(7f, Yaw(across), 0f));
                else Debug.Log("[DISX] Snapshot: no water near a hole for the pool-edge view");
                // Up a redwood: beside the giant sequoia nearest a tee, looking up its trunk.
                Renderer best = null; float bestD = float.MaxValue;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (!r.name.Contains("Sequoia")) continue;
                    var p = new Vector2(r.transform.position.x, r.transform.position.z);
                    float dd = float.MaxValue; foreach (var h in world.Course.Holes) dd = Mathf.Min(dd, Vector2.Distance(p, h.Tee));
                    if (dd < bestD) { bestD = dd; best = r; }
                }
                if (best != null)
                {
                    var foot = best.transform.position;
                    Vector2 f2 = new Vector2(foot.x, foot.z), toward = h1.Tee - f2;
                    toward = toward.sqrMagnitude > 0.01f ? toward.normalized : Vector2.up;
                    Vector2 at = f2 + toward * (7f * best.transform.lossyScale.x + 2f);
                    Shot("redwood-up", new Vector3(at.x, Ground(at) + 1.65f, at.y), new Vector3(-58f, Yaw(-toward), 0f));
                }
                else Debug.Log("[DISX] Snapshot: no sequoia for the redwood-up view");
                // Toward the sun and away from it, from the first tee.
                var sun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindAnyObjectByType<Light>();
                if (sun != null)
                {
                    Vector3 toSun = -sun.transform.forward;
                    float sunYaw = Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg;
                    float sunPitch = -Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg;
                    Vector2 t2 = h1.Tee - h1.Direction * 2f;
                    var e1 = new Vector3(t2.x, Ground(t2) + 1.65f, t2.y);
                    Shot("toward-sun", e1, new Vector3(Mathf.Clamp(sunPitch * 0.6f, -30f, 5f), sunYaw, 0f));
                    Shot("away-from-sun", e1, new Vector3(3f, sunYaw + 180f, 0f));
                }
            }
            Shot("valley-from-tee", new Vector3(0f, 1.6f, -1.5f), new Vector3(2f, 0f, 0f));
            Shot("valley-left", new Vector3(0f, 1.6f, -1.5f), new Vector3(0f, -45f, 0f));
            Shot("valley-right", new Vector3(0f, 1.6f, -1.5f), new Vector3(0f, 50f, 0f));
            Shot("valley-high", new Vector3(20f, 40f, -80f), new Vector3(12f, 0f, 0f));

            // The room opening: a stand-in room around the player, half open.
            var portal = withRoom ? Object.FindAnyObjectByType<RoomPortal>() : null;
            if (portal != null)
            {
                var room = RoomModel.StandInAround(new Vector3(0f, 1.6f, -1.5f), Vector3.forward, 0f);
                portal.Build(room, new Vector3(0f, 1.6f, -1.5f));
                portal.SetDirection(Vector3.forward);
                portal.SetGlow(0f);
                portal.SetReveal(35f);
                Shot("room-opening", new Vector3(0.3f, 1.6f, -2.8f), new Vector3(5f, 0f, 0f));
                portal.SetReveal(100f);
                Shot("room-open", new Vector3(0.3f, 1.6f, -2.8f), new Vector3(5f, 0f, 0f));
                portal.SetReveal(0f); portal.SetGlow(1f);
                Shot("room-choose", new Vector3(0.3f, 1.6f, -2.8f), new Vector3(5f, 0f, 0f));
                // Out of the way again, or the next seed's first views are taken inside the room.
                portal.SetReveal(360f); portal.SetGlow(0f);
                portal.gameObject.SetActive(false);
            }
        }

        /// <summary>A dry spot a step from water near a hole, and the direction across the water.</summary>
        static bool FindShore(WorldGenerator world, out Vector2 shore, out Vector2 across)
        {
            shore = across = Vector2.zero;
            float best = float.MaxValue;
            foreach (var h in world.Course.Holes)
            {
                Vector2 mid = Vector2.Lerp(h.Tee, h.Basket, 0.5f);
                for (float x = -70f; x <= 70f; x += 2f)
                    for (float z = -70f; z <= 70f; z += 2f)
                    {
                        Vector2 p = mid + new Vector2(x, z);
                        float d = Vector2.Distance(p, h.Tee);
                        if (d >= best || !world.InWater(p.x, p.y)) continue;
                        // Walk back toward the tee to the shore.
                        Vector2 back = (h.Tee - p).normalized, q = p;
                        int steps = 0;
                        while (world.InWater(q.x, q.y) && steps++ < 40) q += back * 0.5f;
                        if (steps >= 40) continue;
                        best = d; shore = q + back * 0.8f; across = -back;
                    }
            }
            return best < float.MaxValue;
        }
    }
}
