using System.IO;
using DiscGolf.Platform;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Batch: -executeMethod DiscGolf.EditorTools.DiscGolfSnapshot.Shots
    /// Renders the scene from the tee to PNGs in Builds/Snapshots so the look can be checked
    /// without a headset: the valley, and the room part-way through opening (stand-in room).
    /// </summary>
    public static class DiscGolfSnapshot
    {
        public static void Shots()
        {
            var scene = EditorSceneManager.OpenScene(DiscGolfSetup.ScenePath);
            var course = GameObject.Find("Course");
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "Course" || go.name == "Sky Dome") go.SetActive(true);
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds/Snapshots"));
            Directory.CreateDirectory(dir);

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
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials)
                    if (m == null || m.shader == null || !m.shader.isSupported || m.shader.name.Contains("Error"))
                        Debug.Log("[DISX] Snapshot: broken material on " + r.name + ": " + (m == null ? "none" : m.name + " / " + (m.shader != null ? m.shader.name : "no shader")));
            var sky = GameObject.Find("Sky Dome");
            var world = Object.FindAnyObjectByType<DiscGolf.World.WorldGenerator>();
            int seed = 1;
            int.TryParse(System.Environment.GetEnvironmentVariable("DISX_SEED") ?? "1", out seed);
            if (world != null) { world.Recipe = seed == 1 ? DiscGolf.World.WorldRecipe.Valley(1) : DiscGolf.World.WorldRecipe.Varied(seed); world.GenerateNow(); }

            void Shot(string name, Vector3 pos, Vector3 euler)
            {
                cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
                if (sky != null) sky.transform.position = pos;
                var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                RenderTexture.active = null;
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Debug.Log("[DISX] Snapshot " + name);
            }

            // Every hole from its tee, and the whole course from above.
            string only = System.Environment.GetEnvironmentVariable("DISX_HOLES");
            if (world != null && world.Course != null)
            {
                var basketT = GameObject.Find("Basket")?.transform;
                foreach (var h in world.Course.Holes)
                {
                    if (!string.IsNullOrEmpty(only) && !only.Contains(h.Number.ToString())) continue;
                    Vector2 d = h.Direction;
                    Vector2 eye2 = h.Tee - d * 2f;
                    var eye = new Vector3(eye2.x, world.HeightAt(eye2.x, eye2.y) + 1.65f, eye2.y);
                    if (basketT != null) basketT.localPosition = new Vector3(h.Basket.x, world.HeightAt(h.Basket.x, h.Basket.y) + 0f, h.Basket.y);
                    float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
                    Shot($"hole{h.Number}-tee", eye, new Vector3(4f, yaw, 0f));
                    Vector2 mid = Vector2.Lerp(h.Tee, h.Basket, 0.5f) - d * 30f + new Vector2(d.y, -d.x) * 22f;
                    Shot($"hole{h.Number}-above", new Vector3(mid.x, world.HeightAt(mid.x, mid.y) + 26f, mid.y), new Vector3(30f, yaw - 25f, 0f));
                }
                Vector2 c = Vector2.zero; foreach (var h in world.Course.Holes) c += (h.Tee + h.Basket) * 0.5f; c /= world.Course.Holes.Count;
                Shot("course-map", new Vector3(c.x, 620f, c.y), new Vector3(90f, 0f, 0f));
            }
            Shot("valley-from-tee", new Vector3(0f, 1.6f, -1.5f), new Vector3(2f, 0f, 0f));
            Shot("valley-left", new Vector3(0f, 1.6f, -1.5f), new Vector3(0f, -45f, 0f));
            {
                cam.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, -1.5f), Quaternion.Euler(0f, -45f, 0f));
                foreach (var px in new[] { new Vector2(780f, 650f), new Vector2(150f, 500f) })
                {
                    var ray = cam.ScreenPointToRay(new Vector3(px.x, px.y, 0f) * (cam.pixelWidth / 1600f));
                    foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                    {
                        var rr = mf.GetComponent<Renderer>();
                        if (rr != null && rr.enabled && rr.bounds.IntersectRay(ray, out float dd) && dd < 3000f && rr.bounds.size.y > 40f)
                            Debug.Log($"[DISX] Snapshot probe {px}: {mf.name} at {rr.bounds.center} size {rr.bounds.size} dist {dd:0}");
                    }
                }
            }
            Shot("valley-right", new Vector3(0f, 1.6f, -1.5f), new Vector3(0f, 50f, 0f));
            Shot("valley-high", new Vector3(20f, 40f, -80f), new Vector3(12f, 0f, 0f));

            // The room opening: a stand-in room around the player, half open.
            var portal = Object.FindAnyObjectByType<RoomPortal>();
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
            }
        }
    }
}
