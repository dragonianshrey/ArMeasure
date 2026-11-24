using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public static class MeasurePhase23Setup
{
    const string ScenePath = "Assets/ArMeasure/Scenes/MeasureScene.unity";
    const string ArtIcons = "Assets/ArMeasure/Textures/Icons";
    const string ArtUi = "Assets/ArMeasure/Textures/UI";

    [MenuItem("AR Measure/Apply Phase 2-3")]
    public static string Apply()
    {
        AssetDatabase.Refresh();
        ConfigureTextureImporters();

        var committedMat = CreateOrUpdateMaterial("Assets/ArMeasure/Materials/CommittedLine.mat", "ArMeasure/MeasureLine",
            new Color(1f, 0.9f, 0.28f, 1f), 0f);
        var previewMat = CreateOrUpdateMaterial("Assets/ArMeasure/Materials/PreviewLine.mat", "ArMeasure/MeasureLine",
            new Color(0.45f, 0.95f, 1f, 0.85f), 0.04f);
        var pointMat = CreateOrUpdateMaterial("Assets/ArMeasure/Materials/PointDot.mat", "ArMeasure/PointDot",
            new Color(1f, 1f, 1f, 0.98f), 0f);
        var snapMat = CreateOrUpdateMaterial("Assets/ArMeasure/Materials/SnapHalo.mat", "ArMeasure/PointDot",
            new Color(1f, 0.85f, 0.2f, 0.95f), 0f);
        if (snapMat.HasProperty("_Inner"))
            snapMat.SetFloat("_Inner", 0.62f);
        if (snapMat.HasProperty("_Outer"))
            snapMat.SetFloat("_Outer", 0.94f);
        EditorUtility.SetDirty(snapMat);

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var planeManager = Object.FindFirstObjectByType<ARPlaneManager>();
        if (planeManager != null)
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;

        var app = Object.FindFirstObjectByType<MeasureApp>();
        if (app == null)
            throw new System.InvalidOperationException("MeasureApp not found in MeasureScene.");

        HideLegacy("PointA");
        HideLegacy("PointB");
        HideLegacy("DistanceLabelCanvas");

        var markerTemplate = CreateMarkerTemplate(pointMat);
        var committedLine = PrepareCommittedLine(committedMat);
        var previewLine = PreparePreviewLine(previewMat);
        var labelTemplate = CreateLabelTemplate();
        var ui = CreateOrRefreshUi();

        BindApp(app, markerTemplate, committedLine, previewLine, labelTemplate, ui);

        AssignAppIcons();
        PlayerSettings.productName = "ArMeasure";
        PlayerSettings.bundleVersion = "0.3.0";
        PlayerSettings.Android.bundleVersionCode = 3;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();

        var msg = $"phase23 applied version={PlayerSettings.bundleVersion} versionCode={PlayerSettings.Android.bundleVersionCode} icons={HasIcons()} ui=True";
        Debug.Log("[MeasurePhase23Setup] " + msg);
        return msg;
    }

    static void ConfigureTextureImporters()
    {
        SetupIconImporter($"{ArtIcons}/AppIcon.png", false);
        SetupIconImporter($"{ArtIcons}/AppIconBackground.png", false);
        SetupIconImporter($"{ArtIcons}/AppIconForeground.png", false);
        SetupSpriteImporter($"{ArtUi}/IconUndo.png", Vector4.zero);
        SetupSpriteImporter($"{ArtUi}/IconTrash.png", Vector4.zero);
        SetupSpriteImporter($"{ArtUi}/IconNew.png", Vector4.zero);
        SetupSpriteImporter($"{ArtUi}/RoundedRect.png", new Vector4(32f, 32f, 32f, 32f));
        SetupSpriteImporter($"{ArtUi}/Pill.png", new Vector4(56f, 56f, 56f, 56f));
    }

    static void SetupIconImporter(string path, bool sprite)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
            return;
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.maxTextureSize = 1024;
        var android = new TextureImporterPlatformSettings
        {
            name = "Android",
            overridden = true,
            maxTextureSize = 1024,
            format = TextureImporterFormat.RGBA32,
            textureCompression = TextureImporterCompression.Uncompressed
        };
        importer.SetPlatformTextureSettings(android);
        importer.SaveAndReimport();
    }

    static void SetupSpriteImporter(string path, Vector4 border)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
            return;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.spriteBorder = border;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    static Material CreateOrUpdateMaterial(string path, string shaderName, Color color, float dash)
    {
        var shader = Shader.Find(shaderName);
        if (shader == null)
            throw new System.InvalidOperationException("Shader not found: " + shaderName);

        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }

        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", color);
        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Dash"))
            mat.SetFloat("_Dash", dash);
        if (mat.HasProperty("_DashFill"))
            mat.SetFloat("_DashFill", 0.55f);
        if (mat.HasProperty("_Inner") && dash <= 0f && path.Contains("PointDot"))
            mat.SetFloat("_Inner", 0f);
        if (mat.HasProperty("_Outer"))
            mat.SetFloat("_Outer", 0.92f);
        if (mat.HasProperty("_Softness"))
            mat.SetFloat("_Softness", 0.08f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void HideLegacy(string name)
    {
        var go = GameObject.Find(name);
        if (go != null)
            go.SetActive(false);
    }

    static Transform CreateMarkerTemplate(Material material)
    {
        var go = GameObject.Find("PointMarkerTemplate");
        if (go != null)
            Object.DestroyImmediate(go);

        go = new GameObject("PointMarkerTemplate");
        var filter = go.AddComponent<MeshFilter>();
        var renderer = go.AddComponent<MeshRenderer>();
        var mesh = new Mesh { name = "PointDotQuad" };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f)
        };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        const string meshPath = "Assets/ArMeasure/Textures/PointDotQuad.asset";
        var existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existingMesh != null)
        {
            existingMesh.Clear();
            existingMesh.vertices = mesh.vertices;
            existingMesh.uv = mesh.uv;
            existingMesh.triangles = mesh.triangles;
            existingMesh.RecalculateNormals();
            existingMesh.RecalculateBounds();
            EditorUtility.SetDirty(existingMesh);
            mesh = existingMesh;
        }
        else
        {
            AssetDatabase.CreateAsset(mesh, meshPath);
        }
        filter.sharedMesh = mesh;
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        go.SetActive(false);
        return go.transform;
    }

    static LineRenderer PrepareCommittedLine(Material material)
    {
        var go = GameObject.Find("MeasureLine");
        if (go == null)
            go = new GameObject("MeasureLine");
        go.name = "MeasureLine";
        var line = go.GetComponent<LineRenderer>();
        if (line == null)
            line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 0;
        line.numCapVertices = 4;
        line.numCornerVertices = 4;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Tile;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sharedMaterial = material;
        line.startWidth = 0.006f;
        line.endWidth = 0.006f;
        go.SetActive(false);
        return line;
    }

    static LineRenderer PreparePreviewLine(Material material)
    {
        var go = GameObject.Find("PreviewLine");
        if (go == null)
            go = new GameObject("PreviewLine");
        go.name = "PreviewLine";
        var line = go.GetComponent<LineRenderer>();
        if (line == null)
            line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 0;
        line.numCapVertices = 4;
        line.numCornerVertices = 4;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Tile;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sharedMaterial = material;
        line.startWidth = 0.005f;
        line.endWidth = 0.005f;
        go.SetActive(true);
        return line;
    }

    static Transform CreateLabelTemplate()
    {
        var existing = GameObject.Find("DistanceLabelTemplate");
        if (existing != null)
            Object.DestroyImmediate(existing);

        var world = new GameObject("DistanceLabelTemplate", typeof(Canvas), typeof(CanvasScaler));
        var canvas = world.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 50;
        var rt = world.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(420f, 140f);
        world.transform.localScale = Vector3.one * 0.001f;

        var bgGo = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgGo.transform.SetParent(world.transform, false);
        var bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        var bg = bgGo.GetComponent<Image>();
        bg.color = new Color(0.05f, 0.07f, 0.1f, 0.82f);
        var pill = LoadSprite("Assets/ArMeasure/Textures/UI/Pill.png");
        if (pill != null)
        {
            bg.sprite = pill;
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 1.1f;
        }

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(world.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(16f, 8f);
        textRt.offsetMax = new Vector2(-16f, -8f);
        var text = textGo.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                    ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = 64;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 28;
        text.resizeTextMaxSize = 68;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = "";
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        world.SetActive(false);
        return world.transform;
    }

    struct UiRefs
    {
        public Button Undo;
        public Button Clear;
        public Button NewChain;
        public Button Units;
        public Text UnitsLabel;
        public Text ScanHint;
        public Text TotalLabel;
        public GameObject TotalHost;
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
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;

        if (Object.FindFirstObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

        var safeGo = new GameObject("SafeArea", typeof(RectTransform), typeof(SafeAreaFitter));
        safeGo.transform.SetParent(canvasGo.transform, false);
        var safeRt = safeGo.GetComponent<RectTransform>();
        safeRt.anchorMin = Vector2.zero;
        safeRt.anchorMax = Vector2.one;
        safeRt.offsetMin = Vector2.zero;
        safeRt.offsetMax = Vector2.zero;

        var scan = CreateScanHint(safeGo.transform);
        var bar = CreateBottomBar(safeGo.transform);
        var rounded = LoadSprite("Assets/ArMeasure/Textures/UI/RoundedRect.png");
        if (rounded != null)
        {
            var img = bar.GetComponent<Image>();
            img.sprite = rounded;
            img.type = Image.Type.Sliced;
            img.color = new Color(0.05f, 0.06f, 0.08f, 0.78f);
        }

        var undo = CreateIconButton(bar, "UndoButton", "Undo", "Assets/ArMeasure/Textures/UI/IconUndo.png", 0);
        var clear = CreateIconButton(bar, "ClearButton", "Clear", "Assets/ArMeasure/Textures/UI/IconTrash.png", 1);
        var neu = CreateIconButton(bar, "NewButton", "New", "Assets/ArMeasure/Textures/UI/IconNew.png", 2);
        var units = CreateUnitsButton(bar, 3);

        var total = CreateTotalPill(safeGo.transform);

        return new UiRefs
        {
            Undo = undo,
            Clear = clear,
            NewChain = neu,
            Units = units.button,
            UnitsLabel = units.label,
            ScanHint = scan,
            TotalLabel = total.label,
            TotalHost = total.host
        };
    }

    static Text CreateScanHint(Transform parent)
    {
        var go = new GameObject("ScanHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.08f, 0.76f);
        rt.anchorMax = new Vector2(0.92f, 0.90f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                    ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = 42;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = "Move your phone slowly to find a surface";
        var outline = go.GetComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(2f, -2f);
        return text;
    }

    static RectTransform CreateBottomBar(Transform parent)
    {
        var go = new GameObject("BottomBar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.04f, 0f);
        rt.anchorMax = new Vector2(0.96f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 20f);
        rt.sizeDelta = new Vector2(0f, 156f);
        go.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.08f, 0.78f);
        return rt;
    }

    static Button CreateIconButton(Transform parent, string name, string caption, string spritePath, int slot)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(slot * 0.25f, 0f);
        rt.anchorMax = new Vector2((slot + 1) * 0.25f, 1f);
        rt.offsetMin = new Vector2(8f, 8f);
        rt.offsetMax = new Vector2(-8f, -8f);
        var image = go.GetComponent<Image>();
        image.color = new Color(1f, 1f, 1f, 0.06f);
        var rounded = LoadSprite("Assets/ArMeasure/Textures/UI/RoundedRect.png");
        if (rounded != null)
        {
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
        }

        var button = go.GetComponent<Button>();
        var colors = button.colors;
        colors.normalColor = new Color(1f, 1f, 1f, 1f);
        colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
        colors.pressedColor = new Color(0.8f, 0.9f, 1f, 1f);
        colors.selectedColor = colors.normalColor;
        button.colors = colors;
        button.targetGraphic = image;

        var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(go.transform, false);
        var iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0.5f, 0.42f);
        iconRt.anchorMax = new Vector2(0.5f, 0.42f);
        iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.anchoredPosition = new Vector2(0f, 16f);
        iconRt.sizeDelta = new Vector2(56f, 56f);
        var icon = iconGo.GetComponent<Image>();
        icon.sprite = LoadSprite(spritePath);
        icon.color = Color.white;
        icon.preserveAspect = true;
        icon.raycastTarget = false;

        var textGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = new Vector2(0f, 0f);
        textRt.anchorMax = new Vector2(1f, 0.38f);
        textRt.offsetMin = Vector2.zero;
        textRt.offsetMax = Vector2.zero;
        var text = textGo.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                    ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = 28;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(1f, 1f, 1f, 0.9f);
        text.text = caption;
        text.raycastTarget = false;
        return button;
    }

    static (Button button, Text label) CreateUnitsButton(Transform parent, int slot)
    {
        var go = new GameObject("UnitsButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(slot * 0.25f, 0f);
        rt.anchorMax = new Vector2((slot + 1) * 0.25f, 1f);
        rt.offsetMin = new Vector2(8f, 8f);
        rt.offsetMax = new Vector2(-8f, -8f);
        var image = go.GetComponent<Image>();
        image.color = new Color(1f, 1f, 1f, 0.06f);
        var rounded = LoadSprite("Assets/ArMeasure/Textures/UI/RoundedRect.png");
        if (rounded != null)
        {
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
        }

        var button = go.GetComponent<Button>();
        button.targetGraphic = image;

        var unitGo = new GameObject("Unit", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        unitGo.transform.SetParent(go.transform, false);
        var unitRt = unitGo.GetComponent<RectTransform>();
        unitRt.anchorMin = new Vector2(0f, 0.32f);
        unitRt.anchorMax = new Vector2(1f, 1f);
        unitRt.offsetMin = Vector2.zero;
        unitRt.offsetMax = Vector2.zero;
        var unit = unitGo.GetComponent<Text>();
        unit.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                    ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        unit.fontSize = 48;
        unit.fontStyle = FontStyle.Bold;
        unit.alignment = TextAnchor.MiddleCenter;
        unit.color = Color.white;
        unit.text = "m";
        unit.raycastTarget = false;

        var capGo = new GameObject("Caption", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        capGo.transform.SetParent(go.transform, false);
        var capRt = capGo.GetComponent<RectTransform>();
        capRt.anchorMin = new Vector2(0f, 0f);
        capRt.anchorMax = new Vector2(1f, 0.38f);
        capRt.offsetMin = Vector2.zero;
        capRt.offsetMax = Vector2.zero;
        var cap = capGo.GetComponent<Text>();
        cap.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                   ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        cap.fontSize = 28;
        cap.alignment = TextAnchor.MiddleCenter;
        cap.color = new Color(1f, 1f, 1f, 0.9f);
        cap.text = "Units";
        cap.raycastTarget = false;
        return (button, unit);
    }

    static (GameObject host, Text label) CreateTotalPill(Transform parent)
    {
        var go = new GameObject("TotalPill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 188f);
        rt.sizeDelta = new Vector2(520f, 88f);
        var img = go.GetComponent<Image>();
        img.color = new Color(0.05f, 0.06f, 0.08f, 0.78f);
        var pill = LoadSprite("Assets/ArMeasure/Textures/UI/Pill.png");
        if (pill != null)
        {
            img.sprite = pill;
            img.type = Image.Type.Sliced;
        }

        var textGo = new GameObject("TotalLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(16f, 4f);
        textRt.offsetMax = new Vector2(-16f, -4f);
        var text = textGo.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                    ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = 44;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = "";
        go.SetActive(false);
        return (go, text);
    }

    static void BindApp(MeasureApp app, Transform markerTemplate, LineRenderer committed, LineRenderer preview,
        Transform labelTemplate, UiRefs ui)
    {
        var so = new SerializedObject(app);
        so.FindProperty("markerTemplate").objectReferenceValue = markerTemplate;
        so.FindProperty("committedLineTemplate").objectReferenceValue = committed;
        so.FindProperty("previewLine").objectReferenceValue = preview;
        so.FindProperty("labelTemplate").objectReferenceValue = labelTemplate;
        so.FindProperty("undoButton").objectReferenceValue = ui.Undo;
        so.FindProperty("clearButton").objectReferenceValue = ui.Clear;
        so.FindProperty("newChainButton").objectReferenceValue = ui.NewChain;
        so.FindProperty("unitsButton").objectReferenceValue = ui.Units;
        so.FindProperty("unitsButtonLabel").objectReferenceValue = ui.UnitsLabel;
        so.FindProperty("scanHint").objectReferenceValue = ui.ScanHint;
        so.FindProperty("totalLabel").objectReferenceValue = ui.TotalLabel;
        so.FindProperty("totalHost").objectReferenceValue = ui.TotalHost;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(app);
    }

    static void AssignAppIcons()
    {
        var legacy = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtIcons}/AppIcon.png");
        var background = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtIcons}/AppIconBackground.png");
        var foreground = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtIcons}/AppIconForeground.png");
        if (legacy == null || background == null || foreground == null)
            throw new System.InvalidOperationException("App icon textures are missing.");

        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { legacy }, IconKind.Application);
        PlayerSettings.SetIcons(NamedBuildTarget.Android, new[] { legacy }, IconKind.Application);

        var kinds = PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android);
        foreach (var kind in kinds)
        {
            var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
            if (icons == null || icons.Length == 0)
                continue;
            for (int i = 0; i < icons.Length; i++)
            {
                if (icons[i].maxLayerCount >= 2)
                    icons[i].SetTextures(background, foreground);
                else
                    icons[i].SetTexture(legacy);
            }
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
        }
    }

    static bool HasIcons()
    {
        var icons = PlayerSettings.GetIcons(NamedBuildTarget.Android, IconKind.Application);
        return icons != null && icons.Length > 0 && icons[0] != null;
    }

    static Sprite LoadSprite(string path)
    {
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
