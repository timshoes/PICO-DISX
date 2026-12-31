using System.Linq;
using DiscGolf.Course;
using DiscGolf.Throwing;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// The practice field: the game's own rig, bag, discs, basket and throwing on flat ground, without
    /// the landscape, as a separate app ("DISX Throwing") beside the game. Made from the Throw Lab scene
    /// on every build, so it always has the current throwing.
    /// </summary>
    public static class DiscGolfPractice
    {
        const string ScenePath = "Assets/_Project/Scenes/PracticeField.unity";

        [MenuItem("DiscGolf/Rebuild Practice Field Scene")]
        public static void BuildScene()
        {
            var scene = EditorSceneManager.OpenScene(DiscGolfSetup.ScenePath, OpenSceneMode.Single);
            GameObject Root(string name) => scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);
            var hub = Object.FindAnyObjectByType<ThrowInput>();
            var course = Root("Course").transform;
            var basket = course.Find("Basket");

            // Everything that belongs to the landscape, the round and the arrival.
            foreach (var name in new[] { "World Generator", "Hole", "Room", "Gaze Aim", "Diagnostics", "Diagnostics Panel", "Backdrop", "Arrival Prompt", "Sky Dome" })
                if (Root(name) != null) Object.DestroyImmediate(Root(name));
            for (int i = course.childCount - 1; i >= 0; i--)
                if (course.GetChild(i) != basket) Object.DestroyImmediate(course.GetChild(i).gameObject);
            var board = basket.Find("Scoreboard");
            if (board != null) Object.DestroyImmediate(board.gameObject);

            // The bag's own material takes its light from the landscape.
            Object.FindAnyObjectByType<DiscBag>().BodyMaterial = Load("Leaves");

            var grass = Load("Grass"); var stripe = Load("Leaves"); var chalk = Load("Concrete");
            Box(course, "Ground", new Vector3(0f, -0.5f, 100f), new Vector3(400f, 1f, 500f), grass, true);
            // Mown bands and white lines every 10 m, so distance reads at a glance.
            for (int d = 0; d < 120; d += 20) Box(course, $"Band {d}", new Vector3(0f, 0.01f, d + 5f), new Vector3(40f, 0.02f, 10f), stripe, false);
            for (int d = 0; d <= 120; d += 10)
            {
                Box(course, $"Line {d}", new Vector3(0f, 0.02f, d), new Vector3(40f, 0.05f, 0.25f + d * 0.006f), chalk, false);
                if (d > 0 && (d == 10 || d % 20 == 0)) Text(course, $"{d} m", new Vector3(-d * (0.45f - d * 0.0028f), 0.3f + d * 0.035f, d), 0.03f + d * 0.0045f, TextAnchor.LowerCenter);
            }

            Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>().Camera.farClipPlane = 700f;
            // Real throws only: pointing and pulling (for the emulator) would share the A and B buttons.
            hub.Sources = hub.Sources.Where(x => !(x is CaddieThrowSource)).ToArray();
            var field = course.gameObject.AddComponent<PracticeField>();
            field.Hub = hub;
            field.Basket = basket;
            field.MarkerMaterial = Load("BasketBand");
            field.Sign = Text(course, "", new Vector3(-2.7f, 1.75f, 1.7f), 0.0125f, TextAnchor.UpperLeft);
            field.Sign.transform.localRotation = Quaternion.LookRotation(new Vector3(-2.4f, 0f, 2.1f));
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[DISX] Practice field scene saved, objects: " + string.Join(", ", scene.GetRootGameObjects().Select(g => g.name)));
        }

        /// <summary>Two pictures of the field from where the player stands, in Builds/Review/practice-field.</summary>
        public static void Shots()
        {
            BuildScene();
            string dir = System.IO.Path.GetFullPath("../Builds/Review/practice-field");
            System.IO.Directory.CreateDirectory(dir);
            var cam = Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>().Camera;
            var field = Object.FindAnyObjectByType<PracticeField>();
            field.Sign.text = "<b>Practice field</b>\nBasket  10 m\nPower  real\n\nTake a disc from the bag at your hip.\nHold the grip, swing, let go.\n\nA or X   move the basket\nB or Y   change the power";
            var target = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
            cam.targetTexture = target; cam.fieldOfView = 80f;
            Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>().Camera.Render();   // the first batch-mode frame has wrong colours
            foreach (var (name, d, yaw) in new[] { ("basket-10m", 10f, 0f), ("basket-40m", 40f, -30f) })
            {
                field.Basket.localPosition = new Vector3(0f, 0f, d);
                cam.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.Euler(4f, yaw, 0f));
                cam.Render();
                RenderTexture.active = target;
                var tex = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); tex.Apply();
                System.IO.File.WriteAllBytes($"{dir}/{name}.png", tex.EncodeToPNG());
            }
            cam.targetTexture = null; RenderTexture.active = null;
            Debug.Log("[DISX] Practice field pictures in " + dir);
        }

        /// <summary>Quest build under its own app name, so it never replaces the game on the headset.</summary>
        public static void BuildQuest()
        {
            string id = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), name = PlayerSettings.productName;
            bool ok = false;
            try
            {
                BuildScene();
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, id + ".throwing");
                PlayerSettings.productName = "DISX Throwing";
                ok = DiscGolfSetup.BuildQuestScene(ScenePath, "PICO-DISX-practice-quest.apk");
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, id);
                PlayerSettings.productName = name;
                AssetDatabase.SaveAssets();
            }
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        static Material Load(string name) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/Materials/{name}.mat");

        static void Box(Transform parent, string name, Vector3 at, Vector3 size, Material mat, bool collide)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (!collide) Object.DestroyImmediate(go.GetComponent<Collider>());
        }

        static TextMesh Text(Transform parent, string text, Vector3 at, float size, TextAnchor anchor)
        {
            var go = new GameObject("Sign " + text);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var tm = go.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            go.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = anchor;
            tm.richText = true;
            tm.color = Color.white;
            tm.text = text;
            return tm;
        }
    }
}
