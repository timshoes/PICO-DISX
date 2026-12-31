using System.Collections.Generic;
using System.IO;
using System.Linq;
using DiscGolf.Core;
using DiscGolf.Diagnostics;
using DiscGolf.Course;
using DiscGolf.Flight;
using DiscGolf.Platform;
using DiscGolf.Throwing;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Hands.OpenXR;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace DiscGolf.EditorTools
{
    /// <summary>
    /// Repeatable project setup, scene generation and builds, so the whole Sprint 1 setup is code
    /// (reviewable in a PR) rather than clicks. Every step has a menu item under DiscGolf and a
    /// static method for batch mode:
    ///   Unity.exe -batchmode -quit -projectPath DiscGolf -executeMethod DiscGolf.EditorTools.DiscGolfSetup.SetupAll
    ///   Unity.exe -batchmode -quit -projectPath DiscGolf -executeMethod DiscGolf.EditorTools.DiscGolfSetup.BuildPico
    /// </summary>
    public static class DiscGolfSetup
    {
        const string Root = "Assets/_Project";
        const string MaterialsDir = Root + "/Materials";
        public const string ScenePath = Root + "/Scenes/Sprint1_ThrowLab.unity";
        const string BuildDir = "../Builds";
        public const string PackageId = "com.ruscellaimmersive.picodisx";
        const string OpenXRSettingsPath = "Assets/XR/Settings/OpenXR Package Settings.asset";

        // ------------------------------------------------------------------ menu + batch entry points

        [MenuItem("DiscGolf/Setup All (project settings + Throw Lab scene)")]
        public static void SetupAll()
        {
            ConfigureProject();
            BuildThrowLabScene();
            Debug.Log("[DISX] SetupAll done");
        }

        [MenuItem("DiscGolf/Configure Project Settings")]
        public static void ConfigureProject()
        {
            PlayerSettings.companyName = "Ruscella Immersive";
            PlayerSettings.productName = "PICO-DISX";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, PackageId);
            PlayerSettings.Android.forceInternetPermission = true;   // Claude proxy + network test
            PlayerSettings.Android.bundleVersionCode = Mathf.Max(PlayerSettings.Android.bundleVersionCode, 1);

            // PICO OpenXR project settings: declare hand tracking alongside controllers.
            var pico = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Resources/PICOProjectSetting.asset");
            if (pico != null)
            {
                var so = new SerializedObject(pico);
                SetBool(so, "isHandTracking", true);
                SetEnum(so, "handTrackingSupportType", 0); // ControllersAndHands
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pico);
            }

            ApplyXRFeatures(XRTarget.Pico);
            EnsureSceneInBuild();
            AssetDatabase.SaveAssets();
            Debug.Log("[DISX] Project configured");
        }

        [MenuItem("DiscGolf/Build/PICO APK")]
        public static void BuildPico() => FailIf(!Build(XRTarget.Pico, "PICO-DISX-pico.apk"));

        /// <summary>Tell a batch run that the build failed, once the project's settings are back.</summary>
        static void FailIf(bool failed) { if (failed && Application.isBatchMode) EditorApplication.Exit(1); }

        [MenuItem("DiscGolf/Build/Quest APK")]
        public static void BuildQuest()
        {
            bool ok = false;
            try { ok = Build(XRTarget.Quest, "PICO-DISX-quest.apk"); }
            finally { ApplyXRFeatures(XRTarget.Pico); AssetDatabase.SaveAssets(); } // PICO stays the default
            FailIf(!ok);
        }

        /// <summary>A Quest build of another scene (the practice field).</summary>
        internal static bool BuildQuestScene(string scene, string fileName)
        {
            try { return Build(XRTarget.Quest, fileName, scene); }
            finally { ApplyXRFeatures(XRTarget.Pico); AssetDatabase.SaveAssets(); }
        }

        // ------------------------------------------------------------------ XR features per target

        public enum XRTarget { Pico, Quest }

        /// <summary>
        /// One project, two OpenXR feature sets. PICO features and Meta's features cannot both be on
        /// in the Android OpenXR settings, so the build script swaps them. Gameplay only uses
        /// standard OpenXR, XR Hands and Input System bindings, so the code is the same for both.
        /// </summary>
        public static void ApplyXRFeatures(XRTarget target)
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings == null) { Debug.LogError("[DISX] No OpenXR settings for Android"); return; }

            bool pico = target == XRTarget.Pico;
            // PICO's features live in the same settings asset but are not always returned by
            // settings.GetFeatures(), so walk the asset's Android sub-assets directly.
            var androidFeatures = AssetDatabase.LoadAllAssetsAtPath(OpenXRSettingsPath)
                .OfType<OpenXRFeature>().Where(f => f.name.EndsWith(" Android")).ToList();
            foreach (var f in androidFeatures)
            {
                var ns = f.GetType().Namespace ?? "";
                if (ns.StartsWith("ByteDance")) Enable(f, pico);
            }
            // Never on: PICO features we don't use and that add permissions or cost.
            foreach (var f in androidFeatures)
            {
                string n = f.GetType().Name;
                if (n == "BodyTrackingFeature" || n == "FacialSimulationFeature" || n == "LayerSecureContentFeature" ||
                    n == "PICOSpatialMesh" || n == "PICOSpatialAnchor")
                    Enable(f, false);
            }

            Enable(settings.GetFeature<HandTracking>(), true);
            Enable(settings.GetFeature<HandInteractionProfile>(), true);
            // Eye gaze for aiming by looking: PICO 4 Pro / Ultra have eye tracking; Quest 2 and 3 do not.
            Enable(settings.GetFeature<UnityEngine.XR.OpenXR.Features.Interactions.EyeGazeInteraction>(), pico);
            Enable(settings.GetFeature<MetaHandTrackingAim>(), !pico);
            Enable(settings.GetFeature<MetaQuestFeature>(), !pico);
            Enable(settings.GetFeature<OculusTouchControllerProfile>(), !pico);
            Enable(settings.GetFeature<MetaQuestTouchPlusControllerProfile>(), !pico);
            // Quest passthrough: Unity's Meta OpenXR package provides it through AR Foundation.
            var metaSession = settings.GetFeature<UnityEngine.XR.OpenXR.Features.Meta.ARSessionFeature>();
            var metaCamera = settings.GetFeature<UnityEngine.XR.OpenXR.Features.Meta.ARCameraFeature>();
            if (metaSession == null || metaCamera == null) Debug.LogWarning("[DISX] Meta OpenXR passthrough features not found in the OpenXR settings");
            Enable(metaSession, !pico);
            Enable(metaCamera, !pico);
            // The room from Space Setup: walls, floor, ceiling (planes) and furniture (bounding boxes).
            Enable(settings.GetFeature<UnityEngine.XR.OpenXR.Features.Meta.ARPlaneFeature>(), !pico);
            Enable(settings.GetFeature<UnityEngine.XR.OpenXR.Features.Meta.ARBoundingBoxFeature>(), !pico);
            ApplyFoveationSettings(pico, androidFeatures);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"[DISX] OpenXR Android features for {target}: " +
                      string.Join(", ", androidFeatures.Select(f => $"{f.GetType().FullName}={(f.enabled ? "ON" : "off")}")));
        }

        /// <summary>
        /// Foveated rendering on for both headsets. PICO: its own OpenXR foveation feature, fixed by
        /// default (DeviceQuality turns on eye tracking on the Space Pro). Quest: Unity's foveated
        /// rendering feature on the SRP foveation API, which URP needs. The level is set at run time.
        /// </summary>
        static void ApplyFoveationSettings(bool pico, List<OpenXRFeature> androidFeatures)
        {
            foreach (var f in androidFeatures)
            {
                if (f is UnityEngine.XR.OpenXR.Features.FoveatedRenderingFeature) Enable(f, !pico);
                if (f is MetaQuestFeature)
                {
                    var so = new SerializedObject(f);
                    var api = so.FindProperty("m_foveatedRenderingApi");
                    if (api != null && api.intValue != 1) { api.intValue = 1; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(f); }
                }
            }
#if ENABLE_PICO_OPENXR_SDK
            var pxr = ByteDance.PICO.OpenXR.PXR_OpenXRProjectSetting.GetProjectConfig();
            if (pxr != null)
            {
                pxr.foveationEnable = true;
                pxr.foveatedRenderingMode = ByteDance.PICO.OpenXR.FoveationFeature.FoveatedRenderingMode.FixedFoveatedRendering;
                pxr.foveatedRenderingLevel = ByteDance.PICO.OpenXR.FoveationFeature.FoveatedRenderingLevel.Medium;
                pxr.isEyeTracking = true;   // needed for eye-tracked foveation on the Space Pro (and eye-gaze aim)
                EditorUtility.SetDirty(pxr);
            }
#endif
        }

        static void Enable(OpenXRFeature f, bool on)
        {
            if (f == null || f.enabled == on) return;
            f.enabled = on;
            EditorUtility.SetDirty(f);
        }

        // ------------------------------------------------------------------ builds

        static bool Build(XRTarget target, string fileName, string scene = ScenePath)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            ApplyXRFeatures(target);
            EnsureSceneInBuild();
            PlayerSettings.enableFrameTimingStats = true;   // CPU and GPU frame times for the readout
            AssetDatabase.SaveAssets();

            Directory.CreateDirectory(BuildDir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = Path.Combine(BuildDir, fileName),
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.Development,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[DISX] Build {target}: {s.result}, {s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors, {s.totalTime} -> {s.outputPath}");
            return s.result == BuildResult.Succeeded;
        }

        static void EnsureSceneInBuild()
        {
            if (!File.Exists(ScenePath)) return;
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ------------------------------------------------------------------ the Throw Lab scene

        [MenuItem("DiscGolf/Rebuild Throw Lab Scene")]
        public static void BuildThrowLabScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var mats = CreateMaterials();

            // Light and environment
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.6f;
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.38f, 0.47f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.34f, 0.37f, 0.35f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.21f, 0.16f);
            RenderSettings.skybox = mats["Sky"];

            // XR rig
            var originGo = new GameObject("XR Origin");
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(offset.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.1f;   // twice the depth precision of 0.05 m over the long views (no flicker on flat things)
            cam.farClipPlane = 3500f;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();
            var hmd = camGo.AddComponent<TrackedPoseDriver>();
            hmd.positionInput = Prop("<XRHMD>/centerEyePosition", "Vector3");
            hmd.rotationInput = Prop("<XRHMD>/centerEyeRotation", "Quaternion");
            hmd.trackingStateInput = Prop("<XRHMD>/trackingState", "Integer");
            camGo.AddComponent<DesktopRig>();
            var origin = originGo.AddComponent<XROrigin>();
            origin.Origin = originGo;
            origin.CameraFloorOffsetObject = offset;
            origin.Camera = cam;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            origin.CameraYOffset = 1.6f;
            var rig = originGo.AddComponent<XRRig>();
            rig.Origin = origin;
            rig.Head = cam;
            var leftMarker = AddControllerMarker(offset.transform, "Left Controller", "{LeftHand}", mats["Marker"]);
            var rightMarker = AddControllerMarker(offset.transform, "Right Controller", "{RightHand}", mats["Marker"]);

            // Course island, tee and basket (always visible, also over passthrough)
            var course = new GameObject("Course").transform;
            // The valley: ground, river, sandstone arch, forest and boulders (placeholder art).
            LandscapeBuilder.EnsureAssets();
            var island = new GameObject("World");
            island.transform.SetParent(course, false);
            var worldGo = new GameObject("World Generator");
            var world = worldGo.AddComponent<DiscGolf.World.WorldGenerator>();
            world.Parent = island.transform;
            world.LandscapeMaterial = LandscapeBuilder.LandscapeMat;
            world.WaterMaterial = LandscapeBuilder.WaterMat;
            world.FoliageMaterial = LandscapeBuilder.FoliageMat;
            world.WaterfallMaterial = LandscapeBuilder.WaterfallMat;
            world.RainbowMaterial = LandscapeBuilder.RainbowMat;
            world.MistMaterial = LandscapeBuilder.MistMat;
            world.CritterMaterial = LandscapeBuilder.CritterMat;
            world.GrassFieldMaterial = LandscapeBuilder.GrassFieldMat;
            world.LightShaftMaterial = LandscapeBuilder.LightShaftMat;
            Prim(PrimitiveType.Cube, "Tee Pad", course, new Vector3(0f, 0.005f, 0.6f), new Vector3(1.5f, 0.02f, 3f), mats["Concrete"]);
            var basket = BuildBasket(course, new Vector3(0f, 0f, 25f), mats);
            // Pines are obstacles to throw around.
            var courseTrees = new List<Transform>();
            foreach (var (tp, ts) in new[] { (new Vector3(-3f, 0f, 11f), 1.0f), (new Vector3(4f, 0f, 16f), 1.1f), (new Vector3(-5f, 0f, 30f), 0.9f), (new Vector3(5.5f, 0f, 33f), 1.2f), (new Vector3(1.5f, 0f, 7f), 0.8f), (new Vector3(-1.5f, 0f, 22f), 1.0f) })
                courseTrees.Add(LandscapeBuilder.PineObstacle(course, tp, ts));

            // Safety floor far below, for a disc that slips through the ground.
            var catcher = new GameObject("Floor Catcher");
            catcher.transform.position = new Vector3(0f, -40f, 0f);
            catcher.AddComponent<BoxCollider>().size = new Vector3(3000f, 0.1f, 3000f);

            // The valley is the backdrop now; this stays empty for PassthroughBackdrop.
            var backdrop = new GameObject("Backdrop").transform;

            // Disc template (inactive; the bag clones it)
            var template = BuildDiscTemplate(mats);

            // Throwing
            var throwing = new GameObject("Throwing");
            var bag = new GameObject("Disc Bag").AddComponent<DiscBag>();
            bag.DiscTemplate = template;
            bag.BodyMaterial = LandscapeBuilder.LandscapeMat;
            var hands = throwing.AddComponent<HandThrowSource>();
            hands.HoldEulerOffset = new Vector3(0f, 0f, 0f);
            var controller = throwing.AddComponent<ControllerThrowSource>();
            controller.HoldPositionOffset = new Vector3(0f, 0.02f, 0.05f);
            controller.HoldEulerOffset = new Vector3(0f, 0f, 0f);
            controller.GrabThreshold = 0.75f;
            // Bare hands: tracking often drops in the fastest part of a swing, and that counts as the release.
            hands.Judge.LostSpeed = 5f;
            var caddie = throwing.AddComponent<CaddieThrowSource>();
            caddie.Controller = controller;
            caddie.Hands = hands;
            var outline = new GameObject("Hand Outlines").AddComponent<HandOutline>();
            outline.HandMaterial = mats["HandLine"];
            outline.SelectMaterial = mats["HandPinch"];
            outline.LeftHandRoot = AddHandModel(leftMarker.transform.parent.parent, "Left");
            outline.RightHandRoot = AddHandModel(leftMarker.transform.parent.parent, "Right");
            outline.LeftMarker = leftMarker;
            outline.RightMarker = rightMarker;
            outline.Hands = hands;
            var aimLine = new GameObject("Caddie Aim Line").AddComponent<LineRenderer>();
            aimLine.widthMultiplier = 0.04f;
            aimLine.sharedMaterial = mats["Aim"];
            aimLine.shadowCastingMode = ShadowCastingMode.Off;
            aimLine.enabled = false;
            caddie.AimLine = aimLine;
            var reticle = Prim(PrimitiveType.Cylinder, "Caddie Reticle", throwing.transform, Vector3.zero, new Vector3(0.6f, 0.01f, 0.6f), mats["Reticle"], false);
            reticle.SetActive(false);
            caddie.Reticle = reticle.transform;
            caddie.ReticleRenderer = reticle.GetComponent<Renderer>();
            var hub = throwing.AddComponent<ThrowInput>();
            hub.Sources = new ThrowSourceBase[] { hands, controller, caddie };
            hub.Bag = bag;
            hub.AimTarget = basket;

            // Hole 1: strokes, slide to the lie, basket catch, scoreboard over the basket
            var holeGo = new GameObject("Hole");
            var hole = holeGo.AddComponent<HoleFlow>();
            hole.CourseRoot = course;
            hole.Tee = course.Find("Tee Pad");
            // The generated course lays its own pad at every tee; this one stays as the marker only.
            if (hole.Tee != null && hole.Tee.TryGetComponent<Renderer>(out var teeR)) teeR.enabled = false;
            hole.Basket = basket;
            hole.Island = island.transform;
            hole.Catch = basket.GetComponent<BasketCatch>();
            hole.GlowMaterial = Mat("Glow", Shader.Find("DiscGolf/Glow"), Color.white, 0f);

            hole.Trees = courseTrees.ToArray();
            hole.IslandRadius = 300f;
            var menu = holeGo.AddComponent<HoleMenu>();
            menu.Hole = hole;
            menu.ButtonMaterial = mats["Button"];
            menu.ButtonPressedMaterial = mats["ButtonPressed"];
            var leftTip = new GameObject("Tip").transform; leftTip.SetParent(leftMarker.transform.parent, false); leftTip.localPosition = new Vector3(0f, 0f, 0.06f);
            var rightTip = new GameObject("Tip").transform; rightTip.SetParent(rightMarker.transform.parent, false); rightTip.localPosition = new Vector3(0f, 0f, 0.06f);
            menu.ControllerTips = new[] { leftTip, rightTip };
            var features = holeGo.AddComponent<DiscGolf.World.LaneFeatures>();
            features.RockMaterial = LandscapeBuilder.LandscapeMat;
            hole.Features = features;
            world.Features = features;
            hole.World = world;
            // The floating scorecard with Restart, Redo and Exit.
            var card = holeGo.AddComponent<RoundCard>();
            card.Hole = hole;
            card.Menu = menu;
            card.PanelMaterial = mats["CardPanel"];
            card.BarMaterial = mats["CardBar"];
            card.MapMaterial = mats["CardMap"];
            card.Controllers = new[] { leftMarker.transform.parent, rightMarker.transform.parent };
            var board = new GameObject("Scoreboard");
            board.transform.SetParent(basket, false);
            board.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            var tm = board.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.fontSize = 96;
            tm.characterSize = 0.035f;
            tm.anchor = TextAnchor.LowerCenter;
            tm.alignment = TextAlignment.Center;
            tm.richText = true;
            tm.color = Color.white;
            tm.text = "Hole 1";
            board.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
            hole.Scoreboard = tm;

            // Passthrough / backdrop + diagnostics panel
            var diagGo = new GameObject("Diagnostics");
            var pb = diagGo.AddComponent<PassthroughBackdrop>();
            pb.TargetCamera = cam;
            pb.BackdropRoot = backdrop.gameObject;
            pb.SkyboxMaterial = mats["Sky"];
            // Arrival: find the room, choose a direction, open the room onto the valley.
            var sky = LandscapeBuilder.BuildSky();
            sky.AddComponent<FollowHead>();
            var roomGo = new GameObject("Room");
            var scanner = roomGo.AddComponent<RoomScanner>();
            scanner.Passthrough = pb;
            var portal = roomGo.AddComponent<RoomPortal>();
            portal.PortalMaterial = Mat("RoomPortal", Shader.Find("DiscGolf/RoomPortal"), new Color(0.86f, 0.84f, 0.80f), 0f);
            var arrival = roomGo.AddComponent<ArrivalFlow>();
            arrival.Scanner = scanner;
            arrival.Portal = portal;
            arrival.Hole = hole;
            arrival.CourseRoot = course.gameObject;
            arrival.Sky = sky;
            arrival.World = world;
            card.Arrival = arrival;
            // Sound of the place, and aiming by looking.
            var audio = worldGo.AddComponent<DiscGolf.World.WorldAudio>();
            audio.World = world;
            var gazeGo = new GameObject("Gaze Aim");
            var gaze = gazeGo.AddComponent<GazeAim>();
            gaze.Hub = hub;
            gaze.Basket = basket;
            gaze.LineMaterial = Mat("AimLine", Shader.Find("DiscGolf/AimLine"), new Color(1f, 1f, 1f, 0.45f), 0f);
            var promptGo = new GameObject("Arrival Prompt");
            promptGo.transform.position = new Vector3(0f, 1.45f, 1.3f);
            var prompt = promptGo.AddComponent<TextMesh>();
            prompt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            prompt.fontSize = 64;
            prompt.characterSize = 0.012f;
            prompt.anchor = TextAnchor.MiddleCenter;
            prompt.alignment = TextAlignment.Center;
            prompt.color = Color.white;
            promptGo.GetComponent<MeshRenderer>().sharedMaterial = prompt.font.material;
            arrival.Prompt = prompt;

            var diag = diagGo.AddComponent<EmulatorDiagnostics>();
            diag.Backdrop = pb;
            diag.Hands = hands;
            BuildPanel(diag, new Vector3(-0.8f, 1.45f, 1.3f));

            EditorSceneManager.SaveScene(scene, ScenePath);
            EnsureSceneInBuild();
            AssetDatabase.SaveAssets();
            Debug.Log("[DISX] Throw Lab scene saved to " + ScenePath);
        }

        static InputActionProperty Prop(string binding, string controlType) =>
            new InputActionProperty(new InputAction(binding: binding, expectedControlType: controlType));

        const string HandPrefabDir = "Assets/_Project/ThirdParty/XRHandsVisualizer/Prefabs";

        /// <summary>Skinned hand from the XR Hands sample, posed by XRHandSkeletonDriver (PICO and Quest).</summary>
        static GameObject AddHandModel(Transform trackingSpace, string side)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{HandPrefabDir}/{side} Hand Tracking.prefab");
            if (prefab == null) { Debug.LogError($"[DISX] Missing hand prefab for {side}"); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, trackingSpace);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = side + " Hand";
            // We show and hide the mesh ourselves (HandOutline); the sample controller would fight it.
            foreach (var mc in go.GetComponentsInChildren<UnityEngine.XR.Hands.XRHandMeshController>(true)) Object.DestroyImmediate(mc);
            // The sample material is a built-in pipeline shader (magenta under URP) until HandOutline
            // swaps it; start on our own hand material so no frame shows it.
            var rim = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/HandRim.mat");
            if (rim != null) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = rim;
            return go;
        }

        static GameObject AddControllerMarker(Transform parent, string name, string hand, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tpd = go.AddComponent<TrackedPoseDriver>();
            tpd.positionInput = Prop($"<XRController>{hand}/devicePosition", "Vector3");
            tpd.rotationInput = Prop($"<XRController>{hand}/deviceRotation", "Quaternion");
            tpd.trackingStateInput = Prop($"<XRController>{hand}/trackingState", "Integer");
            var marker = Prim(PrimitiveType.Cube, "Marker", go.transform, Vector3.zero, new Vector3(0.03f, 0.03f, 0.08f), mat, false);
            marker.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            return marker;
        }

        static Transform BuildBasket(Transform parent, Vector3 pos, Dictionary<string, Material> mats)
        {
            var root = new GameObject("Basket").transform;
            root.SetParent(parent, false);
            root.position = pos;
            // Standard basket (PDGA-style target): tray 58-81 cm, 66 cm across; chains 81-132 cm;
            // band 132-142 cm, 56 cm across.
            Prim(PrimitiveType.Cylinder, "Pole", root, new Vector3(0f, 0.71f, 0f), new Vector3(0.048f, 0.71f, 0.048f), mats["Metal"]);
            // Open-top tray: a floor plus a ring of wall segments, so discs drop in from above.
            Prim(PrimitiveType.Cylinder, "Tray Floor", root, new Vector3(0f, 0.59f, 0f), new Vector3(0.66f, 0.01f, 0.66f), mats["Metal"]);
            const int wallSegments = 24;
            for (int i = 0; i < wallSegments; i++)
            {
                float a = i * 360f / wallSegments;
                var seg = Prim(PrimitiveType.Cube, "Tray Wall", root, Vector3.zero, new Vector3(0.088f, 0.23f, 0.012f), mats["Metal"]);
                seg.transform.localRotation = Quaternion.Euler(0f, a, 0f);
                seg.transform.localPosition = seg.transform.localRotation * new Vector3(0f, 0.695f, 0.33f);
            }
            // Chains have no collider: BasketCatch decides catch or blow-through from the disc's path.
            Prim(PrimitiveType.Cylinder, "Chains", root, new Vector3(0f, 1.065f, 0f), new Vector3(0.5f, 0.255f, 0.5f), mats["Chains"], false);
            root.gameObject.AddComponent<BasketCatch>();
            Prim(PrimitiveType.Cylinder, "Top Band", root, new Vector3(0f, 1.37f, 0f), new Vector3(0.56f, 0.05f, 0.56f), mats["BasketBand"]);
            Prim(PrimitiveType.Cylinder, "Base", root, new Vector3(0f, 0.02f, 0f), new Vector3(0.5f, 0.02f, 0.5f), mats["Metal"]);
            return root;
        }

        static Transform BuildTree(Transform parent, Vector3 pos, float scale, Dictionary<string, Material> mats, bool colliders)
        {
            var root = new GameObject("Tree").transform;
            root.SetParent(parent, false);
            root.position = pos;
            root.localScale = Vector3.one * scale;
            Prim(PrimitiveType.Cylinder, "Trunk", root, new Vector3(0f, 1.2f, 0f), new Vector3(0.3f, 1.2f, 0.3f), mats["Trunk"], colliders);
            Prim(PrimitiveType.Sphere, "Leaves", root, new Vector3(0f, 3.4f, 0f), new Vector3(2.4f, 3.2f, 2.4f), mats["Leaves"], colliders);
            Prim(PrimitiveType.Sphere, "Leaves Top", root, new Vector3(0.2f, 4.7f, -0.1f), new Vector3(1.5f, 1.9f, 1.5f), mats["Leaves"], colliders);
            return root;
        }

        static GameObject BuildDiscTemplate(Dictionary<string, Material> mats)
        {
            var root = new GameObject("Disc Template");
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 0.175f;
            var flight = root.AddComponent<DiscFlight>();
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            Prim(PrimitiveType.Cylinder, "Body", visual, Vector3.zero, new Vector3(0.21f, 0.011f, 0.21f), mats["Disc"], false);
            var stripe = Prim(PrimitiveType.Cube, "Stripe", visual, new Vector3(0f, 0.0115f, 0.04f), new Vector3(0.03f, 0.002f, 0.09f), mats["DiscStripe"], false);
            stripe.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var colGo = Prim(PrimitiveType.Cylinder, "Collider", root.transform, Vector3.zero, new Vector3(0.21f, 0.011f, 0.21f), null, false);
            Object.DestroyImmediate(colGo.GetComponent<MeshRenderer>());
            var mc = colGo.AddComponent<MeshCollider>();
            mc.sharedMesh = colGo.GetComponent<MeshFilter>().sharedMesh;
            mc.convex = true;
            Object.DestroyImmediate(colGo.GetComponent<MeshFilter>());
            var pmPath = MaterialsDir + "/Disc.physicMaterial";
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(pmPath);
            if (pm == null)
            {
                pm = new PhysicsMaterial("Disc");
                AssetDatabase.CreateAsset(pm, pmPath);
            }
            pm.dynamicFriction = 0.5f;
            pm.staticFriction = 0.6f;
            pm.bounciness = 0.15f;
            EditorUtility.SetDirty(pm);
            mc.sharedMaterial = pm;
            flight.Visual = visual;
            flight.Spec = DiscSpec.StarterBag()[1];
            root.SetActive(false);
            return root;
        }

        static void BuildPanel(EmulatorDiagnostics diag, Vector3 pos)
        {
            var canvasGo = new GameObject("Diagnostics Panel", typeof(RectTransform));
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)canvasGo.transform;
            rt.sizeDelta = new Vector2(1150f, 1150f);
            rt.localScale = Vector3.one * 0.001f;
            rt.position = pos;
            canvasGo.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;

            var bg = new GameObject("Background", typeof(RectTransform)).AddComponent<Image>();
            bg.transform.SetParent(canvasGo.transform, false);
            bg.color = new Color(0.05f, 0.08f, 0.1f, 0.82f);
            Stretch((RectTransform)bg.transform, 0f);

            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
            text.transform.SetParent(canvasGo.transform, false);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 21;
            text.color = Color.white;
            text.supportRichText = true;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.text = "PICO-DISX diagnostics starting...";
            Stretch((RectTransform)text.transform, 24f);

            diag.Panel = canvasGo.transform;
            diag.PanelText = text;
        }

        static void Stretch(RectTransform rt, float pad)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
        }

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider = true)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        // ------------------------------------------------------------------ materials

        static Dictionary<string, Material> CreateMaterials()
        {
            Directory.CreateDirectory(MaterialsDir);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            var m = new Dictionary<string, Material>
            {
                ["Grass"] = Mat("Grass", lit, new Color(0.36f, 0.62f, 0.28f), 0.15f),
                ["GrassFar"] = Mat("GrassFar", lit, new Color(0.32f, 0.55f, 0.27f), 0.1f),
                ["Hill"] = Mat("Hill", lit, new Color(0.30f, 0.50f, 0.30f), 0.05f),
                ["HillFar"] = Mat("HillFar", lit, new Color(0.38f, 0.52f, 0.42f), 0.05f),
                ["Concrete"] = Mat("Concrete", lit, new Color(0.72f, 0.71f, 0.68f), 0.2f),
                ["Trunk"] = Mat("Trunk", lit, new Color(0.40f, 0.28f, 0.18f), 0.1f),
                ["Leaves"] = Mat("Leaves", lit, new Color(0.20f, 0.45f, 0.22f), 0.1f),
                ["Metal"] = Mat("Metal", lit, new Color(0.65f, 0.67f, 0.70f), 0.6f, 0.8f),
                ["Chains"] = Mat("Chains", lit, new Color(0.80f, 0.80f, 0.78f), 0.7f, 0.9f),
                ["BasketBand"] = Mat("BasketBand", lit, new Color(0.95f, 0.55f, 0.15f), 0.4f),
                ["Disc"] = Mat("Disc", lit, Color.white, 0.55f),
                ["DiscStripe"] = Mat("DiscStripe", lit, new Color(0.1f, 0.1f, 0.12f), 0.3f),
                ["Marker"] = Mat("ControllerMarker", lit, new Color(0.9f, 0.9f, 0.95f), 0.4f),
                ["Aim"] = Mat("CaddieAim", unlit, new Color(1f, 0.95f, 0.6f), 0f),
                ["HandLine"] = Mat("HandRim", Shader.Find("DiscGolf/HandRim"), new Color(0.95f, 0.97f, 1f), 0f),
                ["HandPinch"] = Mat("HandRimSelect", Shader.Find("DiscGolf/HandRim"), new Color(1f, 0.85f, 0.2f), 0f),
                ["Button"] = Mat("MenuButton", unlit, new Color(0.10f, 0.32f, 0.36f), 0f),
                ["ButtonPressed"] = Mat("MenuButtonPressed", unlit, new Color(0.95f, 0.75f, 0.2f), 0f),
                ["CardPanel"] = Mat("CardPanel", unlit, new Color(0.05f, 0.09f, 0.10f), 0f),
                ["CardBar"] = Mat("CardBar", unlit, new Color(0.85f, 0.88f, 0.86f), 0f),
                ["CardMap"] = Mat("CardMap", unlit, Color.white, 0f),
                ["Reticle"] = Mat("CaddieReticle", unlit, new Color(1f, 1f, 1f), 0f),
            };

            var skyPath = MaterialsDir + "/Sky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(sky, skyPath);
            }
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_AtmosphereThickness", 0.85f);
            sky.SetColor("_SkyTint", new Color(0.45f, 0.62f, 0.85f));
            sky.SetColor("_GroundColor", new Color(0.42f, 0.5f, 0.38f));
            sky.SetFloat("_Exposure", 1.25f);
            EditorUtility.SetDirty(sky);
            m["Sky"] = sky;
            return m;
        }

        static Material Mat(string name, Shader shader, Color color, float smoothness, float metallic = 0f)
        {
            var path = $"{MaterialsDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ helpers

        static void SetBool(SerializedObject so, string field, bool value)
        {
            var p = so.FindProperty(field);
            if (p != null) p.boolValue = value;
            else Debug.LogWarning($"[DISX] {so.targetObject.name} has no field {field}");
        }

        static void SetEnum(SerializedObject so, string field, int value)
        {
            var p = so.FindProperty(field);
            if (p != null) p.enumValueIndex = value;
        }
    }
}
