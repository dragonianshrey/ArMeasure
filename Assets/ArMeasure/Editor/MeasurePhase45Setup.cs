using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public static class MeasurePhase45Setup
{
    const string ScenePath = "Assets/ArMeasure/Scenes/MeasureScene.unity";
    const string ArtUi = "Assets/ArMeasure/Textures/UI";

    [MenuItem("AR Measure/Apply Phase 4-5")]
    public static string Apply()
    {
        AssetDatabase.Refresh();
        SetupSpriteImporter($"{ArtUi}/IconShare.png", Vector4.zero);
        SetupSpriteImporter($"{ArtUi}/RoundedRect.png", new Vector4(32f, 32f, 32f, 32f));
        SetupSpriteImporter($"{ArtUi}/Pill.png", new Vector4(56f, 56f, 56f, 56f));
        SetupSpriteImporter($"{ArtUi}/IconUndo.png", Vector4.zero);
        SetupSpriteImporter($"{ArtUi}/IconTrash.png", Vector4.zero);
        SetupSpriteImporter($"{ArtUi}/IconNew.png", Vector4.zero);

        var areaFill = CreateOrUpdateMaterial("Assets/ArMeasure/Materials/AreaFill.mat", "ArMeasure/AreaFill",
            new Color(0.25f, 0.75f, 1f, 0.28f), 0f);
        var heightGuide = CreateOrUpdateMaterial("Assets/ArMeasure/Materials/HeightGuide.mat", "ArMeasure/MeasureLine",
            new Color(0.55f, 1f, 0.65f, 0.9f), 0.05f);

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var planeManager = Object.FindFirstObjectByType<ARPlaneManager>();
        if (planeManager != null)
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;

        var app = Object.FindFirstObjectByType<MeasureApp>();
        if (app == null)
            throw new System.InvalidOperationException("MeasureApp not found in MeasureScene.");

        DestroyIfExists("PointA");
        DestroyIfExists("PointB");

        var ui = CreateOrRefreshUi();
        BindApp(app, ui, areaFill, planeManager);

        var guideGo = GameObject.Find("HeightGuide");
        if (guideGo == null)
            guideGo = new GameObject("HeightGuide");
        var guide = guideGo.GetComponent<LineRenderer>();
        if (guide == null)
            guide = guideGo.AddComponent<LineRenderer>();
        guide.useWorldSpace = true;
        guide.positionCount = 0;
        guide.numCapVertices = 4;
        guide.numCornerVertices = 4;
        guide.alignment = LineAlignment.View;
        guide.textureMode = LineTextureMode.Tile;
        guide.shadowCastingMode = ShadowCastingMode.Off;
        guide.receiveShadows = false;
        guide.sharedMaterial = heightGuide;
        guide.startWidth = 0.005f;
        guide.endWidth = 0.005f;

        PlayerSettings.productName = "ArMeasure";
        PlayerSettings.bundleVersion = "0.4.0";
        PlayerSettings.Android.bundleVersionCode = 4;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();

        var msg = $"phase45 applied version={PlayerSettings.bundleVersion} versionCode={PlayerSettings.Android.bundleVersionCode} ui=True areaFill={areaFill != null}";
        Debug.Log("[MeasurePhase45Setup] " + msg);
        return msg;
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
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void DestroyIfExists(string name)
    {
        var go = GameObject.Find(name);
        if (go != null)
            Object.DestroyImmediate(go);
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
        public Button DistanceMode;
        public Button AreaMode;
        public Button HeightMode;
        public Button Share;
        public Text ModeHint;
        public Canvas Chrome;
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

        var scan = CreateHint(safeGo.transform, "ScanHint",
            new Vector2(0.08f, 0.78f), new Vector2(0.92f, 0.90f),
            "Move your phone slowly to find a surface");
        var modeHint = CreateHint(safeGo.transform, "ModeHint",
            new Vector2(0.08f, 0.64f), new Vector2(0.92f, 0.76f),
            "");
        modeHint.gameObject.SetActive(false);

        var bar = CreateBottomBar(safeGo.transform);
        var rounded = LoadSprite($"{ArtUi}/RoundedRect.png");
        if (rounded != null)
        {
            var img = bar.GetComponent<Image>();
            img.sprite = rounded;
            img.type = Image.Type.Sliced;
            img.color = new Color(0.05f, 0.06f, 0.08f, 0.82f);
        }

        var modeRow = CreateRow(bar, "ModeRow", 1f, 80f);
        var distance = CreateModeButton(modeRow, "DistanceModeButton", "Distance", 0, 3);
        var area = CreateModeButton(modeRow, "AreaModeButton", "Area", 1, 3);
        var height = CreateModeButton(modeRow, "HeightModeButton", "Height", 2, 3);
        Highlight(distance, true);

        var actionRow = CreateRow(bar, "ActionRow", 0f, 156f);
        var undo = CreateIconButton(actionRow, "UndoButton", "Undo", $"{ArtUi}/IconUndo.png", 0, 5);
        var clear = CreateIconButton(actionRow, "ClearButton", "Clear", $"{ArtUi}/IconTrash.png", 1, 5);
        var neu = CreateIconButton(actionRow, "NewButton", "New", $"{ArtUi}/IconNew.png", 2, 5);
        var units = CreateUnitsButton(actionRow, 3, 5);
        var share = CreateIconButton(actionRow, "ShareButton", "Share", $"{ArtUi}/IconShare.png", 4, 5);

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
            TotalHost = total.host,
            DistanceMode = distance,
            AreaMode = area,
            HeightMode = height,
            Share = share,
            ModeHint = modeHint,
            Chrome = canvas
        };
    }

    static RectTransform CreateBottomBar(Transform parent)
    {
        var go = new GameObject("BottomBar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.03f, 0f);
        rt.anchorMax = new Vector2(0.97f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 16f);
        rt.sizeDelta = new Vector2(0f, 244f);
        go.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.08f, 0.82f);
        return rt;
    }

    static RectTransform CreateRow(Transform parent, string name, float pivotY, float height)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, pivotY);
        rt.anchorMax = new Vector2(1f, pivotY);
        rt.pivot = new Vector2(0.5f, pivotY);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, height);
        if (pivotY > 0.5f)
            rt.anchoredPosition = new Vector2(0f, -6f);
        return rt;
    }

    static Button CreateModeButton(Transform parent, string name, string caption, int slot, int count)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(slot / (float)count, 0f);
        rt.anchorMax = new Vector2((slot + 1) / (float)count, 1f);
        rt.offsetMin = new Vector2(8f, 10f);
        rt.offsetMax = new Vector2(-8f, -8f);
        var image = go.GetComponent<Image>();
        image.color = new Color(1f, 1f, 1f, 0.06f);
        var rounded = LoadSprite($"{ArtUi}/Pill.png") ?? LoadSprite($"{ArtUi}/RoundedRect.png");
        if (rounded != null)
        {
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
        }

        var button = go.GetComponent<Button>();
        button.targetGraphic = image;

        var textGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = Vector2.zero;
        textRt.offsetMax = Vector2.zero;
        var text = textGo.GetComponent<Text>();
        text.font = UiFont();
        text.fontSize = 30;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = caption;
        text.raycastTarget = false;
        return button;
    }

    static void Highlight(Button button, bool on)
    {
        var image = button.GetComponent<Image>();
        if (image != null)
            image.color = on ? new Color(1f, 1f, 1f, 0.22f) : new Color(1f, 1f, 1f, 0.06f);
    }

    static Button CreateIconButton(Transform parent, string name, string caption, string spritePath, int slot, int count)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(slot / (float)count, 0f);
        rt.anchorMax = new Vector2((slot + 1) / (float)count, 1f);
        rt.offsetMin = new Vector2(4f, 8f);
        rt.offsetMax = new Vector2(-4f, -4f);
        var image = go.GetComponent<Image>();
        image.color = new Color(1f, 1f, 1f, 0.06f);
        var rounded = LoadSprite($"{ArtUi}/RoundedRect.png");
        if (rounded != null)
        {
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
        }

        var button = go.GetComponent<Button>();
        button.targetGraphic = image;

        var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(go.transform, false);
        var iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0.5f, 0.42f);
        iconRt.anchorMax = new Vector2(0.5f, 0.42f);
        iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.anchoredPosition = new Vector2(0f, 16f);
        iconRt.sizeDelta = new Vector2(48f, 48f);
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
        text.font = UiFont();
        text.fontSize = 24;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(1f, 1f, 1f, 0.9f);
        text.text = caption;
        text.raycastTarget = false;
        return button;
    }

    static (Button button, Text label) CreateUnitsButton(Transform parent, int slot, int count)
    {
        var go = new GameObject("UnitsButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(slot / (float)count, 0f);
        rt.anchorMax = new Vector2((slot + 1) / (float)count, 1f);
        rt.offsetMin = new Vector2(4f, 8f);
        rt.offsetMax = new Vector2(-4f, -4f);
        var image = go.GetComponent<Image>();
        image.color = new Color(1f, 1f, 1f, 0.06f);
        var rounded = LoadSprite($"{ArtUi}/RoundedRect.png");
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
        unit.font = UiFont();
        unit.fontSize = 42;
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
        cap.font = UiFont();
        cap.fontSize = 24;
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
        rt.anchoredPosition = new Vector2(0f, 272f);
        rt.sizeDelta = new Vector2(560f, 88f);
        var img = go.GetComponent<Image>();
        img.color = new Color(0.05f, 0.06f, 0.08f, 0.78f);
        var pill = LoadSprite($"{ArtUi}/Pill.png");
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
        text.font = UiFont();
        text.fontSize = 44;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = "";
        go.SetActive(false);
        return (go, text);
    }

    static Text CreateHint(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, string message)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var text = go.GetComponent<Text>();
        text.font = UiFont();
        text.fontSize = 38;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = message;
        var outline = go.GetComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(2f, -2f);
        return text;
    }

    static void BindApp(MeasureApp app, UiRefs ui, Material areaFill, ARPlaneManager planeManager)
    {
        var so = new SerializedObject(app);
        SetRef(so, "undoButton", ui.Undo);
        SetRef(so, "clearButton", ui.Clear);
        SetRef(so, "newChainButton", ui.NewChain);
        SetRef(so, "unitsButton", ui.Units);
        SetRef(so, "unitsButtonLabel", ui.UnitsLabel);
        SetRef(so, "scanHint", ui.ScanHint);
        SetRef(so, "totalLabel", ui.TotalLabel);
        SetRef(so, "totalHost", ui.TotalHost);
        SetRef(so, "distanceModeButton", ui.DistanceMode);
        SetRef(so, "areaModeButton", ui.AreaMode);
        SetRef(so, "heightModeButton", ui.HeightMode);
        SetRef(so, "shareButton", ui.Share);
        SetRef(so, "modeHint", ui.ModeHint);
        SetRef(so, "chromeCanvas", ui.Chrome);
        SetRef(so, "areaFillMaterial", areaFill);
        SetRef(so, "planeManager", planeManager);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(app);
    }

    static void SetRef(SerializedObject so, string name, Object value)
    {
        var p = so.FindProperty(name);
        if (p != null)
            p.objectReferenceValue = value;
    }

    static Sprite LoadSprite(string path)
    {
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static Font UiFont()
    {
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
               ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
    }
}
