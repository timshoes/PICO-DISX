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

            var feats = Object.FindAnyObjectByType<DiscGolf.World.LaneFeatures>();
            var courseT = GameObject.Find("Course")?.transform;
            var basketT = GameObject.Find("Basket")?.transform;
            if (basketT != null) basketT.localPosition = new Vector3(3f, basketT.localPosition.y, 42f);
            if (feats != null && courseT != null) feats.Layout(courseT, Vector3.zero, new Vector3(3f, 0f, 42f), seed * 13 + 5);
            Shot("lane-from-tee", new Vector3(0f, 1.6f, -1.5f), new Vector3(4f, 3f, 0f));
            Shot("lane-above", new Vector3(-14f, 16f, -12f), new Vector3(32f, 28f, 0f));
            Shot("valley-from-tee", new Vector3(0f, 1.6f, -1.5f), new Vector3(2f, 0f, 0f));
            Shot("valley-left", new Vector3(0f, 1.6f, -1.5f), new Vector3(0f, -45f, 0f));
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
