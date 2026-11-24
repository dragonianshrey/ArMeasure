using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;

/// <summary>
/// Configures Android player settings, XR Plug-in Management (ARCore Required),
/// and the measure scene. Safe to re-run.
/// </summary>
public static class MeasureProjectSetup
{
    const string ScenePath = "Assets/ArMeasure/Scenes/MeasureScene.unity";
    const string PrefabFolder = "Assets/ArMeasure/Prefabs";
    const string MaterialsFolder = "Assets/ArMeasure/Materials";
    const string PackageName = "com.shreyas.armeasure";
    const string ProductName = "ArMeasure";
    const string CompanyName = "Shreyas S";
    const string CameraUsage = "The camera is used to measure distances in the real world.";

    [MenuItem("AR Measure/Setup Project")]
    public static void Setup()
    {
        Directory.CreateDirectory(PrefabFolder);
        Directory.CreateDirectory(MaterialsFolder);
        Directory.CreateDirectory("Assets/XR");

        ConfigurePlayerSettings();
        ConfigureXrPlugin();
        ConfigureUrpRenderers();
        var sceneOk = ConfigureScene();
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveOpenScenes();

        var backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android);
        var apis = string.Join(", ", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android));
        var arcore = ARCoreSettings.currentSettings;
        var requirement = arcore != null ? arcore.requirement.ToString() : "missing";
        Debug.Log(
            $"[MeasureProjectSetup] done scene={sceneOk} package={PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)} " +
            $"minSdk={PlayerSettings.Android.minSdkVersion} arch={PlayerSettings.Android.targetArchitectures} " +
            $"backend={backend} gfx={apis} arcore={requirement} camera='{PlayerSettings.iOS.cameraUsageDescription}'");
    }

    static void ConfigurePlayerSettings()
    {
        PlayerSettings.companyName = CompanyName;
        PlayerSettings.productName = ProductName;
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageName);
        PlayerSettings.bundleVersion = "0.1.0";
        PlayerSettings.Android.bundleVersionCode = 1;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        // Unity 6.3 + ARCore Required + OpenGLES3 primary: API 25 is the plug-in minimum.
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[]
        {
            GraphicsDeviceType.OpenGLES3,
            GraphicsDeviceType.Vulkan
        });
        PlayerSettings.iOS.cameraUsageDescription = CameraUsage;
        // Same string is stored on the iOS field; Android CAMERA permission is added by the ARCore plug-in.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = true;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = true;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.SetMobileMTRendering(NamedBuildTarget.Android, true);
        EditorUserBuildSettings.buildAppBundle = false;
    }

    static void ConfigureXrPlugin()
    {
        var general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
        if (general == null)
        {
            const string generalPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
            var perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(generalPath);
            if (perTarget == null)
            {
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, generalPath);
            }

            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            if (!perTarget.HasSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            general = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
        }
        else if (general.Manager == null)
        {
            var assets = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");
            if (assets.Length > 0)
            {
                var per = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(assets[0]));
                if (per != null && !per.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                    per.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
                general = per != null ? per.SettingsForBuildTarget(BuildTargetGroup.Android) : general;
            }
        }

        if (general == null || general.Manager == null)
            throw new System.InvalidOperationException("Failed to create XR Plug-in Management settings for Android.");

        general.InitManagerOnStart = true;
        var assigned = XRPackageMetadataStore.AssignLoader(
            general.Manager,
            "UnityEngine.XR.ARCore.ARCoreLoader",
            BuildTargetGroup.Android);
        if (!assigned)
            Debug.LogWarning("[MeasureProjectSetup] AssignLoader returned false; ARCore may already be assigned.");

        EditorUtility.SetDirty(general);
        EditorUtility.SetDirty(general.Manager);

        var arcore = ARCoreSettings.currentSettings;
        if (arcore == null)
        {
            arcore = ScriptableObject.CreateInstance<ARCoreSettings>();
            AssetDatabase.CreateAsset(arcore, "Assets/XR/ARCoreSettings.asset");
            ARCoreSettings.currentSettings = arcore;
        }

        arcore.requirement = ARCoreSettings.Requirement.Required;
        arcore.depth = ARCoreSettings.Requirement.Optional;
        EditorUtility.SetDirty(arcore);
    }

    static void ConfigureUrpRenderers()
    {
        foreach (var path in new[]
                 {
                     "Assets/Settings/Mobile_Renderer.asset",
                     "Assets/Settings/PC_Renderer.asset"
                 })
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (renderer == null)
            {
                Debug.LogWarning($"[MeasureProjectSetup] Missing URP renderer at {path}");
                continue;
            }

            AddRendererFeature<ARBackgroundRendererFeature>(renderer, "ARBackgroundRendererFeature");
            AddRendererFeature<ARCommandBufferSupportRendererFeature>(renderer, "ARCommandBufferSupportRendererFeature");

            var so = new SerializedObject(renderer);
            var depthPriming = so.FindProperty("m_DepthPrimingMode") ?? so.FindProperty("depthPrimingMode");
            if (depthPriming != null)
            {
                depthPriming.enumValueIndex = 0; // Disabled
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorUtility.SetDirty(renderer);
        }
    }

    static void AddRendererFeature<T>(ScriptableRendererData renderer, string featureName) where T : ScriptableRendererFeature
    {
        if (renderer.rendererFeatures != null && renderer.rendererFeatures.Any(f => f is T))
            return;

        var feature = ScriptableObject.CreateInstance<T>();
        feature.name = featureName;
        AssetDatabase.AddObjectToAsset(feature, renderer);

        var so = new SerializedObject(renderer);
        var features = so.FindProperty("m_RendererFeatures");
        if (features == null)
        {
            Debug.LogError($"[MeasureProjectSetup] Could not find m_RendererFeatures on {renderer.name}");
            return;
        }

        features.arraySize++;
        features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static bool ConfigureScene()
    {
        var scene = File.Exists(ScenePath)
            ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
            : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Start from a clean measure scene; keep a directional light for shaded planes.
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "Directional Light")
                continue;
            Object.DestroyImmediate(root);
        }

        if (Object.FindFirstObjectByType<Light>() == null)
        {
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }

        if (Object.FindFirstObjectByType<ARSession>() == null)
        {
            if (!EditorApplication.ExecuteMenuItem("GameObject/XR/AR Session"))
                throw new System.InvalidOperationException("Menu item GameObject/XR/AR Session was not found.");
        }

        var origin = Object.FindFirstObjectByType<XROrigin>();
        if (origin == null)
        {
            if (!EditorApplication.ExecuteMenuItem("GameObject/XR/XR Origin (Mobile AR)"))
                throw new System.InvalidOperationException("Menu item GameObject/XR/XR Origin (Mobile AR) was not found.");
            origin = Object.FindFirstObjectByType<XROrigin>();
        }
        if (origin == null)
            throw new System.InvalidOperationException("XR Origin was not created.");

        var planeManager = origin.GetComponent<ARPlaneManager>();
        if (planeManager == null)
            planeManager = origin.gameObject.AddComponent<ARPlaneManager>();

        var raycastManager = origin.GetComponent<ARRaycastManager>();
        if (raycastManager == null)
            raycastManager = origin.gameObject.AddComponent<ARRaycastManager>();

        var planePrefab = CreateOrLoadPlanePrefab();
        var planeSo = new SerializedObject(planeManager);
        var prefabProp = planeSo.FindProperty("m_PlanePrefab") ?? planeSo.FindProperty("planePrefab");
        if (prefabProp != null)
        {
            prefabProp.objectReferenceValue = planePrefab;
            planeSo.ApplyModifiedPropertiesWithoutUndo();
        }
        else
        {
            planeManager.planePrefab = planePrefab;
        }

        var unlit = GetOrCreateUnlitMaterial("MeasureLine.mat", new Color(1f, 0.85f, 0.15f, 1f));
        var reticleMat = GetOrCreateUnlitMaterial("Reticle.mat", new Color(0.2f, 0.85f, 1f, 0.9f));
        var pointAMat = GetOrCreateUnlitMaterial("PointA.mat", new Color(0.15f, 0.85f, 0.4f, 1f));
        var pointBMat = GetOrCreateUnlitMaterial("PointB.mat", new Color(1f, 0.35f, 0.2f, 1f));

        var appGo = GameObject.Find("MeasureApp");
        if (appGo == null)
            appGo = new GameObject("MeasureApp");

        var app = appGo.GetComponent<MeasureApp>() ?? appGo.AddComponent<MeasureApp>();

        var reticle = CreateMarker("Reticle", 0.06f, 0.003f, reticleMat);
        var pointA = CreateMarker("PointA", 0.025f, 0.025f, pointAMat);
        var pointB = CreateMarker("PointB", 0.025f, 0.025f, pointBMat);
        pointA.SetActive(false);
        pointB.SetActive(false);

        var existingLine = GameObject.Find("MeasureLine");
        if (existingLine != null)
            Object.DestroyImmediate(existingLine);
        var lineGo = new GameObject("MeasureLine");
        var line = lineGo.AddComponent<LineRenderer>();
        line.sharedMaterial = unlit;
        line.useWorldSpace = true;
        line.loop = false;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.numCapVertices = 4;
        line.numCornerVertices = 4;
        line.startWidth = 0.008f;
        line.endWidth = 0.008f;
        line.positionCount = 0;

        var ui = CreateOrRefreshUi();

        BindApp(app, raycastManager, origin.Camera, reticle.transform, pointA.transform, pointB.transform, line, ui);

        if (!File.Exists(ScenePath))
            EditorSceneManager.SaveScene(scene, ScenePath);
        else
            EditorSceneManager.MarkSceneDirty(scene);

        var buildScenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        EditorBuildSettings.scenes = buildScenes;
        return true;
    }

    static GameObject CreateOrLoadPlanePrefab()
    {
        const string path = PrefabFolder + "/ARDefaultPlane.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null)
            return existing;

        if (!EditorApplication.ExecuteMenuItem("GameObject/XR/AR Default Plane"))
            throw new System.InvalidOperationException("Menu item GameObject/XR/AR Default Plane was not found.");
        var plane = GameObject.Find("AR Default Plane");
        if (plane == null)
            throw new System.InvalidOperationException("AR Default Plane was not created.");
        var prefab = PrefabUtility.SaveAsPrefabAsset(plane, path);
        Object.DestroyImmediate(plane);
        return prefab;
    }

    static Material GetOrCreateUnlitMaterial(string fileName, Color color)
    {
        var path = $"{MaterialsFolder}/{fileName}";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
        if (mat == null)
        {
            mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(fileName) };
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }

        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", color);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static GameObject CreateMarker(string name, float radius, float height, Material material)
    {
        var go = GameObject.Find(name) ?? GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
        var collider = go.GetComponent<Collider>();
        if (collider != null)
            Object.DestroyImmediate(collider);
        var renderer = go.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        return go;
    }

    struct UiRefs
    {
        public Text DistanceLabel;
        public Transform LabelPivot;
        public Button Undo;
        public Button Clear;
        public Button Units;
        public Text UnitsLabel;
    }

    static UiRefs CreateOrRefreshUi()
    {
        var canvasGo = GameObject.Find("MeasureCanvas");
        if (canvasGo != null)
            Object.DestroyImmediate(canvasGo);

        canvasGo = new GameObject("MeasureCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        scaler.matchWidthOrHeight = 0.5f;

        if (Object.FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es.GetComponent<InputSystemUIInputModule>();
        }

        var bar = CreateUiPanel(canvasGo.transform, "ButtonBar", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0, 80), new Vector2(980, 140), new Color(0f, 0f, 0f, 0.45f));

        var undo = CreateUiButton(bar, "UndoButton", "Undo", new Vector2(-320, 0));
        var clear = CreateUiButton(bar, "ClearButton", "Clear", new Vector2(0, 0));
        var units = CreateUiButton(bar, "UnitsButton", "Metric", new Vector2(320, 0));

        // World-space distance label follows the midpoint of the measured segment.
        var worldCanvasGo = GameObject.Find("DistanceLabelCanvas");
        if (worldCanvasGo != null)
            Object.DestroyImmediate(worldCanvasGo);

        worldCanvasGo = new GameObject("DistanceLabelCanvas", typeof(Canvas), typeof(CanvasScaler));
        var worldCanvas = worldCanvasGo.GetComponent<Canvas>();
        worldCanvas.renderMode = RenderMode.WorldSpace;
        var worldRt = worldCanvasGo.GetComponent<RectTransform>();
        worldRt.sizeDelta = new Vector2(600, 160);
        worldCanvasGo.transform.localScale = Vector3.one * 0.001f;

        var labelGo = new GameObject("DistanceLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        labelGo.transform.SetParent(worldCanvasGo.transform, false);
        var labelRt = labelGo.GetComponent<RectTransform>();
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = Vector2.zero;
        labelRt.offsetMax = Vector2.zero;
        var label = labelGo.GetComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                     ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        label.fontSize = 96;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.text = "";
        var outline = labelGo.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(2f, -2f);

        return new UiRefs
        {
            DistanceLabel = label,
            LabelPivot = worldCanvasGo.transform,
            Undo = undo.button,
            Clear = clear.button,
            Units = units.button,
            UnitsLabel = units.label
        };
    }

    static RectTransform CreateUiPanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 pivot, Vector2 anchoredPos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        go.GetComponent<Image>().color = color;
        return rt;
    }

    static (Button button, Text label) CreateUiButton(Transform parent, string name, string caption, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(280, 100);
        rt.anchoredPosition = pos;
        go.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.92f);
        var button = go.GetComponent<Button>();

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = Vector2.zero;
        textRt.offsetMax = Vector2.zero;
        var text = textGo.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                    ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = 42;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(0.1f, 0.1f, 0.12f, 1f);
        text.text = caption;
        return (button, text);
    }

    static void BindApp(MeasureApp app, ARRaycastManager raycastManager, Camera arCamera,
        Transform reticle, Transform pointA, Transform pointB, LineRenderer line, UiRefs ui)
    {
        var so = new SerializedObject(app);
        so.FindProperty("raycastManager").objectReferenceValue = raycastManager;
        so.FindProperty("arCamera").objectReferenceValue = arCamera;
        so.FindProperty("reticle").objectReferenceValue = reticle;
        so.FindProperty("pointAMarker").objectReferenceValue = pointA;
        so.FindProperty("pointBMarker").objectReferenceValue = pointB;
        so.FindProperty("measureLine").objectReferenceValue = line;
        so.FindProperty("distanceLabel").objectReferenceValue = ui.DistanceLabel;
        so.FindProperty("labelPivot").objectReferenceValue = ui.LabelPivot;
        so.FindProperty("undoButton").objectReferenceValue = ui.Undo;
        so.FindProperty("clearButton").objectReferenceValue = ui.Clear;
        so.FindProperty("unitsButton").objectReferenceValue = ui.Units;
        so.FindProperty("unitsButtonLabel").objectReferenceValue = ui.UnitsLabel;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
