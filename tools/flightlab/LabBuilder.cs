using DiscGolf.Diagnostics;
using DiscGolf.Flight;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Builds the keyboard practice field as a Windows program (see make.sh).</summary>
public static class LabBuilder
{
    public static void Build()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        QualitySettings.shadowDistance = 90f;
        QualitySettings.antiAliasing = 4;
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.1f; sun.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        RenderSettings.sun = sun;
        var sky = new Material(Shader.Find("Skybox/Procedural"));
        sky.SetFloat("_AtmosphereThickness", 0.8f);
        AssetDatabase.CreateAsset(sky, "Assets/Sky.mat");
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.55f);

        var grass = Mat("Grass", new Color(0.27f, 0.45f, 0.20f), 0f);
        var chalk = Mat("Chalk", new Color(0.86f, 0.86f, 0.82f), 0f);
        Box("Ground", new Vector3(0f, -0.5f, 150f), new Vector3(600f, 1f, 700f), grass, true);
        for (int d = 0; d <= 160; d += 10)
            Box($"Line {d}", new Vector3(0f, 0.01f, d), new Vector3(d % 20 == 0 ? 30f : 16f, 0.02f, d % 20 == 0 ? 0.25f : 0.12f), chalk, false);
        Box("Centre line", new Vector3(0f, 0.012f, 80f), new Vector3(0.12f, 0.02f, 160f), chalk, false);
        Box("Tee", new Vector3(0f, 0.015f, 0f), new Vector3(1.6f, 0.03f, 3f), chalk, false);

        var cam = new GameObject("Main Camera").AddComponent<Camera>();
        cam.tag = "MainCamera"; cam.farClipPlane = 900f; cam.fieldOfView = 55f;
        cam.gameObject.AddComponent<AudioListener>();
        var lab = new GameObject("Flight Lab").AddComponent<FlightLab>();
        lab.Cam = cam;
        lab.DiscTemplate = Disc(Mat("Disc", Color.white, 0.5f), Mat("Stripe", new Color(0.1f, 0.1f, 0.12f), 0.3f));
        var line = new Material(Shader.Find("Sprites/Default"));
        AssetDatabase.CreateAsset(line, "Assets/Line.mat");
        lab.LineMaterial = line;
        EditorSceneManager.SaveScene(scene, "Assets/FlightLab.unity");

        PlayerSettings.productName = "Flight Lab";
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1600; PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;
        var report = BuildPipeline.BuildPlayer(new[] { "Assets/FlightLab.unity" }, "../FlightLab/FlightLab.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
        Debug.Log($"[DISX] Flight lab build: {report.summary.result}, {report.summary.totalErrors} errors");
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    /// <summary>The same shape, collider and surface as the game's disc (DiscGolfSetup.BuildDiscTemplate).</summary>
    static GameObject Disc(Material body, Material stripe)
    {
        var root = new GameObject("Disc Template");
        root.AddComponent<Rigidbody>();
        var flight = root.AddComponent<DiscFlight>();
        var visual = new GameObject("Visual").transform;
        visual.SetParent(root.transform, false);
        Shape(PrimitiveType.Cylinder, "Body", visual, Vector3.zero, new Vector3(0.21f, 0.011f, 0.21f), body);
        Shape(PrimitiveType.Cube, "Stripe", visual, new Vector3(0f, 0.0115f, 0.04f), new Vector3(0.03f, 0.002f, 0.09f), stripe);
        var col = Shape(PrimitiveType.Cylinder, "Collider", root.transform, Vector3.zero, new Vector3(0.21f, 0.011f, 0.21f), null);
        Object.DestroyImmediate(col.GetComponent<MeshRenderer>());
        var mc = col.AddComponent<MeshCollider>();
        mc.sharedMesh = col.GetComponent<MeshFilter>().sharedMesh; mc.convex = true;
        var pm = new PhysicsMaterial("Disc") { dynamicFriction = 0.5f, staticFriction = 0.6f, bounciness = 0.15f };
        AssetDatabase.CreateAsset(pm, "Assets/Disc.physicMaterial");
        mc.sharedMaterial = pm;
        flight.Visual = visual;
        root.SetActive(false);
        return root;
    }

    static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name; go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localScale = size;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static void Box(string name, Vector3 pos, Vector3 size, Material mat, bool collide)
    {
        var go = Shape(PrimitiveType.Cube, name, null, pos, size, mat);
        if (collide) go.AddComponent<BoxCollider>();
    }

    static Material Mat(string name, Color color, float smooth)
    {
        var m = new Material(Shader.Find("Standard")) { color = color };
        m.SetFloat("_Glossiness", smooth);
        AssetDatabase.CreateAsset(m, $"Assets/{name}.mat");
        return m;
    }
}
