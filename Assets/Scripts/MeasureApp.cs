using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

/// <summary>
/// Spatial tape measure: aim the reticle, tap to chain segments, and read
/// live + committed distances. Phase 1 plane/reticle/hint behaviour is kept.
/// </summary>
[DisallowMultipleComponent]
public class MeasureApp : MonoBehaviour
{
    public enum UnitSystem
    {
        Metric,
        Imperial
    }

    const float ReticlePixels = 80f;
    const float MarkerPixels = 32f;
    const float MarkerMinWorld = 0.002f;
    const float MarkerMaxWorld = 0.08f;
    const float LabelHeightPixels = 86f;
    const float LabelReferenceHeight = 140f;
    const float LinePixels = 5f;
    const float SnapPixels = 52f;
    const float DoubleTapSeconds = 0.35f;
    const float DuplicateEpsilon = 0.003f;
    const float ReticleLerpSpeed = 14f;
    const float ReticleFadeSpeed = 10f;
    const float PlaneScanAlpha = 1f;
    const float PlanePlacedAlpha = 0.2f;
    const float PlaneFadeSpeed = 5f;
    const string PlaneAlphaGlobal = "_PlaneOverlayAlpha";

    static readonly Color ReticleColor = new Color(0.2f, 0.9f, 1f, 0.95f);
    static readonly Color ReticleDimColor = new Color(0.2f, 0.9f, 1f, 0.22f);
    static readonly Color ReticleSnapColor = new Color(1f, 0.85f, 0.2f, 1f);

    [SerializeField] ARRaycastManager raycastManager;
    [SerializeField] ARPlaneManager planeManager;
    [SerializeField] Camera arCamera;
    [SerializeField] Transform reticle;
    [SerializeField] Transform markerTemplate;
    [SerializeField] LineRenderer committedLineTemplate;
    [SerializeField] LineRenderer previewLine;
    [SerializeField] Transform labelTemplate;
    [SerializeField] Button undoButton;
    [SerializeField] Button clearButton;
    [SerializeField] Button newChainButton;
    [SerializeField] Button unitsButton;
    [SerializeField] Text unitsButtonLabel;
    [SerializeField] Text scanHint;
    [SerializeField] Text totalLabel;
    [SerializeField] GameObject totalHost;

    readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
    readonly List<Chain> chains = new List<Chain>();
    readonly List<Transform> markerPool = new List<Transform>();
    readonly List<LineRenderer> linePool = new List<LineRenderer>();
    readonly List<LabelBadge> badgePool = new List<LabelBadge>();

    MaterialPropertyBlock reticleBlock;
    MaterialPropertyBlock snapBlock;

    Chain current;
    Vector3? currentHit;
    Quaternion currentHitRotation = Quaternion.identity;
    UnitSystem units = UnitSystem.Metric;

    bool reticleHasPose;
    float reticleVisibility;
    bool scanHintHidden;
    float planeOverlayAlpha = PlaneScanAlpha;
    MeshRenderer reticleRenderer;
    Transform snapHalo;
    MeshRenderer snapHaloRenderer;
    bool isSnapped;
    bool snappedToLast;
    float lastPlaceTime = -10f;

    Transform markerRoot;
    Transform lineRoot;
    Transform badgeRoot;

    class Chain
    {
        public readonly List<MeasurePoint> points = new List<MeasurePoint>();
    }

    struct MeasurePoint
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    class LabelBadge
    {
        public Transform pivot;
        public Text text;
    }

    void Awake()
    {
        reticleBlock = new MaterialPropertyBlock();
        snapBlock = new MaterialPropertyBlock();

        if (arCamera == null)
            arCamera = Camera.main;
        if (planeManager == null)
            planeManager = FindFirstObjectByType<ARPlaneManager>();
        if (raycastManager == null)
            raycastManager = FindFirstObjectByType<ARRaycastManager>();

        if (undoButton != null)
            undoButton.onClick.AddListener(UndoLast);
        if (clearButton != null)
            clearButton.onClick.AddListener(ClearAll);
        if (newChainButton != null)
            newChainButton.onClick.AddListener(StartNewChain);
        if (unitsButton != null)
            unitsButton.onClick.AddListener(ToggleUnits);

        if (planeManager != null)
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;

        EnsureHierarchy();
        EnsureReticleVisual();
        EnsureSnapHalo();
        EnsureMarkerTemplate();
        EnsureLineTemplates();
        EnsureLabelTemplate();
        EnsureScanHint();
        Shader.SetGlobalFloat(PlaneAlphaGlobal, PlaneScanAlpha);

        if (reticle != null)
        {
            reticle.gameObject.SetActive(true);
            SetReticleVisibility(0f);
        }

        RefreshUnitsButton();
        RefreshTotal();
    }

    void OnEnable()
    {
        EnhancedTouchSupport.Enable();
        if (planeManager != null)
            planeManager.trackablesChanged.AddListener(OnPlanesChanged);
    }

    void OnDisable()
    {
        if (EnhancedTouchSupport.enabled)
            EnhancedTouchSupport.Disable();
        if (planeManager != null)
            planeManager.trackablesChanged.RemoveListener(OnPlanesChanged);
    }

    void Update()
    {
        UpdateReticle();
        HandlePlaceInput();
        UpdateVisuals();
        UpdatePlaneOverlay();
        UpdateScanHint();
    }

    void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> _)
    {
        TryHideScanHint();
    }

    void UpdateReticle()
    {
        currentHit = null;
        isSnapped = false;
        snappedToLast = false;
        if (reticle == null || arCamera == null)
            return;

        var screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        bool hasHit = raycastManager != null
                      && raycastManager.Raycast(screenCenter, hits, TrackableType.PlaneWithinPolygon)
                      && hits.Count > 0;

        Vector3 aimPos = default;
        Quaternion aimRot = currentHitRotation;
        if (hasHit)
        {
            aimPos = hits[0].pose.position;
            aimRot = hits[0].pose.rotation;
        }

        if (TryGetSnap(screenCenter, out var snapPoint))
        {
            aimPos = snapPoint.position;
            aimRot = snapPoint.rotation;
            hasHit = true;
            isSnapped = true;
            if (current != null && current.points.Count > 0
                && (snapPoint.position - current.points[current.points.Count - 1].position).sqrMagnitude
                < DuplicateEpsilon * DuplicateEpsilon)
            {
                snappedToLast = true;
            }
        }

        float targetVis = hasHit ? 1f : 0f;
        reticleVisibility = Mathf.MoveTowards(reticleVisibility, targetVis, ReticleFadeSpeed * Time.deltaTime);

        if (hasHit)
        {
            currentHit = aimPos;
            currentHitRotation = aimRot;

            if (!reticleHasPose)
            {
                reticle.SetPositionAndRotation(aimPos, aimRot);
                reticleHasPose = true;
            }
            else
            {
                float t = 1f - Mathf.Exp(-ReticleLerpSpeed * Time.deltaTime);
                reticle.position = Vector3.Lerp(reticle.position, aimPos, t);
                reticle.rotation = Quaternion.Slerp(reticle.rotation, aimRot, t);
            }

            float worldDiameter = Mathf.Max(WorldSizeForPixels(aimPos, ReticlePixels), 0.01f);
            reticle.localScale = Vector3.one * worldDiameter;
            reticle.position += aimRot * Vector3.up * 0.003f;
        }

        SetReticleVisibility(reticleVisibility);
        UpdateSnapHalo(hasHit ? aimPos : Vector3.zero, aimRot);
        if (reticleVisibility <= 0.001f && !hasHit)
            reticleHasPose = false;
    }

    bool TryGetSnap(Vector2 screenCenter, out MeasurePoint snapped)
    {
        snapped = default;
        if (arCamera == null)
            return false;

        float best = SnapPixels * SnapPixels;
        bool found = false;
        foreach (var chain in chains)
        {
            foreach (var point in chain.points)
            {
                var sp = arCamera.WorldToScreenPoint(point.position);
                if (sp.z <= 0f)
                    continue;
                float dx = sp.x - screenCenter.x;
                float dy = sp.y - screenCenter.y;
                float d2 = dx * dx + dy * dy;
                if (d2 < best)
                {
                    best = d2;
                    snapped = point;
                    found = true;
                }
            }
        }

        return found;
    }

    void SetReticleVisibility(float visibility)
    {
        if (reticleRenderer == null)
            return;

        reticleRenderer.GetPropertyBlock(reticleBlock);
        reticleBlock.SetFloat("_Visibility", visibility);
        reticleBlock.SetColor("_Color", isSnapped ? ReticleSnapColor : ReticleColor);
        reticleBlock.SetColor("_DimColor", isSnapped ? ReticleSnapColor : ReticleDimColor);
        reticleRenderer.SetPropertyBlock(reticleBlock);
        reticleRenderer.enabled = visibility > 0.001f;
    }

    void UpdateSnapHalo(Vector3 position, Quaternion rotation)
    {
        if (snapHalo == null)
            return;

        bool show = isSnapped && reticleVisibility > 0.05f;
        snapHalo.gameObject.SetActive(show);
        if (!show)
            return;

        snapHalo.SetPositionAndRotation(position + rotation * Vector3.up * 0.004f, rotation);
        float size = Mathf.Clamp(WorldSizeForPixels(position, 56f), MarkerMinWorld, MarkerMaxWorld);
        snapHalo.localScale = Vector3.one * size;

        if (snapHaloRenderer != null && snapBlock != null)
        {
            snapHaloRenderer.GetPropertyBlock(snapBlock);
            snapBlock.SetColor("_Color", new Color(1f, 0.85f, 0.2f, 0.95f));
            snapHaloRenderer.SetPropertyBlock(snapBlock);
        }
    }

    void EnsureReticleVisual()
    {
        if (reticle == null)
            return;

        var filter = reticle.GetComponent<MeshFilter>();
        reticleRenderer = reticle.GetComponent<MeshRenderer>();
        if (filter == null)
            filter = reticle.gameObject.AddComponent<MeshFilter>();
        if (reticleRenderer == null)
            reticleRenderer = reticle.gameObject.AddComponent<MeshRenderer>();

        var collider = reticle.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);

        filter.sharedMesh = CreateXzQuadMesh("ReticleQuad");
        reticle.localRotation = Quaternion.identity;

        var mat = Resources.Load<Material>("ReticleRing") ?? FindMaterial("ReticleRing");
        if (mat != null)
            reticleRenderer.sharedMaterial = mat;

        reticleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        reticleRenderer.receiveShadows = false;
        reticle.gameObject.SetActive(true);
    }

    void EnsureSnapHalo()
    {
        if (snapHalo != null)
            return;

        var go = new GameObject("SnapHalo");
        snapHalo = go.transform;
        var filter = go.AddComponent<MeshFilter>();
        snapHaloRenderer = go.AddComponent<MeshRenderer>();
        filter.sharedMesh = CreateXzQuadMesh("SnapHaloQuad");
        var mat = Resources.Load<Material>("SnapHalo") ?? FindMaterial("SnapHalo");
        if (mat != null)
            snapHaloRenderer.sharedMaterial = mat;
        snapHaloRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        snapHaloRenderer.receiveShadows = false;
        go.SetActive(false);
    }

    void EnsureHierarchy()
    {
        markerRoot = EnsureRoot("MeasureMarkers");
        lineRoot = EnsureRoot("MeasureLines");
        badgeRoot = EnsureRoot("MeasureBadges");
    }

    static Transform EnsureRoot(string name)
    {
        var found = GameObject.Find(name);
        if (found != null)
            return found.transform;
        return new GameObject(name).transform;
    }

    void EnsureMarkerTemplate()
    {
        if (markerTemplate != null)
        {
            markerTemplate.gameObject.SetActive(false);
            return;
        }

        var go = new GameObject("PointMarkerTemplate");
        markerTemplate = go.transform;
        var filter = go.AddComponent<MeshFilter>();
        var renderer = go.AddComponent<MeshRenderer>();
        filter.sharedMesh = CreateXyQuadMesh("PointDotQuad");
        var mat = Resources.Load<Material>("PointDot") ?? FindMaterial("PointDot");
        if (mat != null)
            renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        go.SetActive(false);
    }

    void EnsureLineTemplates()
    {
        if (committedLineTemplate == null)
        {
            var existing = GameObject.Find("MeasureLine");
            if (existing != null)
                committedLineTemplate = existing.GetComponent<LineRenderer>();
        }

        if (committedLineTemplate == null)
        {
            var go = new GameObject("MeasureLine");
            committedLineTemplate = go.AddComponent<LineRenderer>();
        }

        ConfigureLine(committedLineTemplate, FindMaterial("CommittedLine") ?? FindMaterial("MeasureLine"), 0f);
        committedLineTemplate.gameObject.SetActive(false);

        if (previewLine == null)
        {
            var existing = GameObject.Find("PreviewLine");
            if (existing != null)
                previewLine = existing.GetComponent<LineRenderer>();
        }

        if (previewLine == null)
        {
            var go = new GameObject("PreviewLine");
            previewLine = go.AddComponent<LineRenderer>();
        }

        ConfigureLine(previewLine, FindMaterial("PreviewLine"), 0.04f);
        previewLine.gameObject.SetActive(true);
        previewLine.positionCount = 0;
    }

    static void ConfigureLine(LineRenderer line, Material material, float dashPeriod)
    {
        line.useWorldSpace = true;
        line.positionCount = 0;
        line.numCapVertices = 4;
        line.numCornerVertices = 4;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Tile;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (material != null)
        {
            line.sharedMaterial = material;
            if (material.HasProperty("_Dash") && dashPeriod > 0f)
            {
                // Instance only if we need a unique dash setting.
                line.material = material;
                line.material.SetFloat("_Dash", dashPeriod);
            }
        }
        line.startWidth = 0.006f;
        line.endWidth = 0.006f;
        line.widthMultiplier = 1f;
    }

    void EnsureLabelTemplate()
    {
        if (labelTemplate != null)
        {
            labelTemplate.gameObject.SetActive(false);
            return;
        }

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
        var pill = FindSprite("Pill") ?? FindSprite("RoundedRect");
        if (pill != null)
        {
            bg.sprite = pill;
            bg.type = Image.Type.Sliced;
        }

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(world.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(16f, 8f);
        textRt.offsetMax = new Vector2(-16f, -8f);
        var text = textGo.GetComponent<Text>();
        text.font = UiFont();
        text.fontSize = 64;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 28;
        text.resizeTextMaxSize = 68;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = "";
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        labelTemplate = world.transform;
        labelTemplate.gameObject.SetActive(false);
    }

    void EnsureScanHint()
    {
        if (scanHint != null)
            return;

        var canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
            return;

        var parent = canvas.transform.Find("SafeArea") ?? canvas.transform;
        var go = new GameObject("ScanHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.08f, 0.76f);
        rt.anchorMax = new Vector2(0.92f, 0.90f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        scanHint = go.GetComponent<Text>();
        scanHint.font = UiFont();
        scanHint.fontSize = 42;
        scanHint.alignment = TextAnchor.MiddleCenter;
        scanHint.color = Color.white;
        scanHint.text = "Move your phone slowly to find a surface";
        var outline = go.GetComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(2f, -2f);
    }

    void UpdateScanHint()
    {
        if (scanHint == null || scanHintHidden)
            return;

        if (planeManager != null && planeManager.trackables.count > 0)
        {
            TryHideScanHint();
            return;
        }

        float pulse = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 2.2f);
        var c = scanHint.color;
        c.a = pulse;
        scanHint.color = c;
    }

    void TryHideScanHint()
    {
        if (scanHintHidden || scanHint == null)
            return;
        if (planeManager == null || planeManager.trackables.count == 0)
            return;

        scanHintHidden = true;
        scanHint.gameObject.SetActive(false);
    }

    void UpdatePlaneOverlay()
    {
        float target = HasAnyPoint() ? PlanePlacedAlpha : PlaneScanAlpha;
        planeOverlayAlpha = Mathf.MoveTowards(planeOverlayAlpha, target, PlaneFadeSpeed * Time.deltaTime);
        Shader.SetGlobalFloat(PlaneAlphaGlobal, planeOverlayAlpha);
    }

    bool HasAnyPoint()
    {
        for (int i = 0; i < chains.Count; i++)
        {
            if (chains[i].points.Count > 0)
                return true;
        }

        return false;
    }

    void HandlePlaceInput()
    {
        if (currentHit == null)
            return;

        if (Touch.activeTouches.Count > 0)
        {
            foreach (var touch in Touch.activeTouches)
            {
                if (touch.phase == UnityEngine.InputSystem.TouchPhase.Began && !IsPointerOverUi(touch.finger.index))
                {
                    OnPlaceTap();
                    return;
                }
            }
        }
        else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !IsPointerOverUi(-1))
        {
            OnPlaceTap();
        }
    }

    static bool IsPointerOverUi(int pointerId)
    {
        if (EventSystem.current == null)
            return false;
        if (pointerId >= 0)
            return EventSystem.current.IsPointerOverGameObject(pointerId);
        return EventSystem.current.IsPointerOverGameObject();
    }

    void OnPlaceTap()
    {
        if (Time.unscaledTime - lastPlaceTime <= DoubleTapSeconds
            && current != null && current.points.Count >= 2)
        {
            StartNewChain();
            return;
        }

        if (snappedToLast && current != null && current.points.Count >= 2)
        {
            StartNewChain();
            return;
        }

        PlacePoint(currentHit.Value, currentHitRotation);
    }

    void PlacePoint(Vector3 position, Quaternion rotation)
    {
        if (current == null)
        {
            current = new Chain();
            chains.Add(current);
        }

        if (current.points.Count > 0)
        {
            var last = current.points[current.points.Count - 1].position;
            if ((last - position).sqrMagnitude < DuplicateEpsilon * DuplicateEpsilon)
                return;
        }

        current.points.Add(new MeasurePoint { position = position, rotation = rotation });
        lastPlaceTime = Time.unscaledTime;
        AndroidHaptics.LightTap();
    }

    public void UndoLast()
    {
        if (current == null || current.points.Count == 0)
        {
            // Re-open the previous chain so undo can walk back through it.
            for (int i = chains.Count - 1; i >= 0; i--)
            {
                if (chains[i].points.Count > 0)
                {
                    current = chains[i];
                    break;
                }

                chains.RemoveAt(i);
            }
        }

        if (current == null || current.points.Count == 0)
            return;

        current.points.RemoveAt(current.points.Count - 1);
        if (current.points.Count == 0)
        {
            chains.Remove(current);
            current = null;
        }

        RefreshTotal();
    }

    public void ClearAll()
    {
        chains.Clear();
        current = null;
        lastPlaceTime = -10f;
        RefreshTotal();
    }

    public void StartNewChain()
    {
        if (current != null && current.points.Count < 2)
        {
            chains.Remove(current);
        }

        current = new Chain();
        chains.Add(current);
        lastPlaceTime = -10f;
        RefreshTotal();
    }

    public void ToggleUnits()
    {
        units = units == UnitSystem.Metric ? UnitSystem.Imperial : UnitSystem.Metric;
        RefreshUnitsButton();
        RefreshTotal();
    }

    void RefreshUnitsButton()
    {
        if (unitsButtonLabel != null)
            unitsButtonLabel.text = units == UnitSystem.Metric ? "m" : "ft";
    }

    void UpdateVisuals()
    {
        int markerCount = 0;
        int lineCount = 0;
        int badgeCount = 0;

        foreach (var chain in chains)
        {
            for (int i = 0; i < chain.points.Count; i++)
                PlaceMarker(GetMarker(markerCount++), chain.points[i]);

            if (chain.points.Count >= 2)
            {
                var line = GetLine(lineCount++);
                line.positionCount = chain.points.Count;
                for (int i = 0; i < chain.points.Count; i++)
                    line.SetPosition(i, chain.points[i].position);
                ApplyLineWidth(line, chain.points[0].position, chain.points[chain.points.Count - 1].position);

                for (int i = 1; i < chain.points.Count; i++)
                {
                    var a = chain.points[i - 1].position;
                    var b = chain.points[i].position;
                    PlaceBadge(GetBadge(badgeCount++), (a + b) * 0.5f, FormatDistance(Vector3.Distance(a, b)));
                }
            }
        }

        bool showPreview = current != null && current.points.Count > 0 && currentHit != null && !snappedToLast;
        if (showPreview)
        {
            var last = current.points[current.points.Count - 1].position;
            var aim = currentHit.Value;
            if ((last - aim).sqrMagnitude > DuplicateEpsilon * DuplicateEpsilon)
            {
                previewLine.positionCount = 2;
                previewLine.SetPosition(0, last);
                previewLine.SetPosition(1, aim);
                ApplyLineWidth(previewLine, last, aim);
                PlaceBadge(GetBadge(badgeCount++), (last + aim) * 0.5f, FormatDistance(Vector3.Distance(last, aim)));
            }
            else
            {
                showPreview = false;
            }
        }

        if (!showPreview && previewLine != null)
            previewLine.positionCount = 0;

        for (int i = markerCount; i < markerPool.Count; i++)
            markerPool[i].gameObject.SetActive(false);
        for (int i = lineCount; i < linePool.Count; i++)
        {
            linePool[i].positionCount = 0;
            linePool[i].gameObject.SetActive(false);
        }
        for (int i = badgeCount; i < badgePool.Count; i++)
            badgePool[i].pivot.gameObject.SetActive(false);

        RefreshTotal();
    }

    void PlaceMarker(Transform marker, MeasurePoint point)
    {
        if (arCamera == null)
        {
            marker.position = point.position;
            marker.gameObject.SetActive(true);
            return;
        }

        var toCamera = point.position - arCamera.transform.position;
        if (toCamera.sqrMagnitude > 0.0001f)
            marker.rotation = Quaternion.LookRotation(toCamera, arCamera.transform.up);
        else
            marker.rotation = point.rotation;

        float size = Mathf.Clamp(WorldSizeForPixels(point.position, MarkerPixels), MarkerMinWorld, MarkerMaxWorld);
        marker.localScale = Vector3.one * size;
        marker.position = point.position + arCamera.transform.forward * -0.003f;
        marker.gameObject.SetActive(true);
    }

    void PlaceBadge(LabelBadge badge, Vector3 mid, string text)
    {
        if (arCamera != null)
        {
            mid += Vector3.up * 0.03f;
            mid -= arCamera.transform.forward * 0.01f;
        }

        badge.pivot.position = mid;
        badge.pivot.gameObject.SetActive(true);
        if (badge.text != null)
            badge.text.text = text;

        if (arCamera != null)
        {
            var toCamera = badge.pivot.position - arCamera.transform.position;
            if (toCamera.sqrMagnitude > 0.0001f)
                badge.pivot.rotation = Quaternion.LookRotation(toCamera, arCamera.transform.up);

            float worldHeight = WorldSizeForPixels(mid, LabelHeightPixels);
            float scale = worldHeight / LabelReferenceHeight;
            badge.pivot.localScale = Vector3.one * Mathf.Clamp(scale, 0.00004f, 0.008f);
        }
    }

    void ApplyLineWidth(LineRenderer line, Vector3 a, Vector3 b)
    {
        var mid = (a + b) * 0.5f;
        float width = Mathf.Clamp(WorldSizeForPixels(mid, LinePixels), 0.003f, 0.03f);
        line.startWidth = width;
        line.endWidth = width;
    }

    Transform GetMarker(int index)
    {
        while (markerPool.Count <= index)
        {
            var instance = Instantiate(markerTemplate, markerRoot);
            instance.name = "PointMarker_" + markerPool.Count;
            markerPool.Add(instance);
        }

        var marker = markerPool[index];
        marker.gameObject.SetActive(true);
        return marker;
    }

    LineRenderer GetLine(int index)
    {
        while (linePool.Count <= index)
        {
            var instance = Instantiate(committedLineTemplate, lineRoot);
            instance.name = "ChainLine_" + linePool.Count;
            instance.gameObject.SetActive(true);
            linePool.Add(instance);
        }

        var line = linePool[index];
        line.gameObject.SetActive(true);
        return line;
    }

    LabelBadge GetBadge(int index)
    {
        while (badgePool.Count <= index)
        {
            var instance = Instantiate(labelTemplate, badgeRoot);
            instance.name = "DistanceBadge_" + badgePool.Count;
            instance.gameObject.SetActive(true);
            var text = instance.GetComponentInChildren<Text>(true);
            badgePool.Add(new LabelBadge { pivot = instance, text = text });
        }

        var badge = badgePool[index];
        badge.pivot.gameObject.SetActive(true);
        return badge;
    }

    void RefreshTotal()
    {
        if (totalLabel == null)
            return;

        float meters = 0f;
        bool any = false;
        if (current != null && current.points.Count > 0)
        {
            for (int i = 1; i < current.points.Count; i++)
                meters += Vector3.Distance(current.points[i - 1].position, current.points[i].position);

            if (currentHit != null && !snappedToLast && current.points.Count > 0)
            {
                var last = current.points[current.points.Count - 1].position;
                float live = Vector3.Distance(last, currentHit.Value);
                if (live > DuplicateEpsilon)
                    meters += live;
            }

            any = current.points.Count > 1 || (currentHit != null && current.points.Count > 0);
            if (current.points.Count == 1 && (currentHit == null || snappedToLast))
                any = false;
        }

        var host = totalHost != null
            ? totalHost
            : (totalLabel.transform.parent != null && totalLabel.transform.parent.name.Contains("Total")
                ? totalLabel.transform.parent.gameObject
                : totalLabel.gameObject);
        host.SetActive(any);
        if (any)
            totalLabel.text = "Total  " + FormatDistance(meters);
        else
            totalLabel.text = "";
    }

    string FormatDistance(float meters)
    {
        if (units == UnitSystem.Metric)
        {
            if (meters < 1f)
                return $"{meters * 100f:0.#} cm";
            return $"{meters:0.00} m";
        }

        const float metersToFeet = 3.280839895f;
        const float metersToInches = 39.37007874f;
        var feet = meters * metersToFeet;
        if (feet < 1f)
            return $"{meters * metersToInches:0.#} in";
        return $"{feet:0.00} ft";
    }

    float WorldSizeForPixels(Vector3 worldPos, float pixels)
    {
        if (arCamera == null)
            return 0.02f;
        float distance = Vector3.Distance(arCamera.transform.position, worldPos);
        distance = Mathf.Max(distance, 0.05f);
        float worldHeight = 2f * distance * Mathf.Tan(arCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        return worldHeight * (pixels / Mathf.Max(Screen.height, 1));
    }

    static Mesh CreateXzQuadMesh(string name)
    {
        var mesh = new Mesh { name = name };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, 0f, -0.5f),
            new Vector3(0.5f, 0f, -0.5f),
            new Vector3(-0.5f, 0f, 0.5f),
            new Vector3(0.5f, 0f, 0.5f)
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
        return mesh;
    }

    static Mesh CreateXyQuadMesh(string name)
    {
        var mesh = new Mesh { name = name };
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
        return mesh;
    }

    static Material FindMaterial(string assetName)
    {
        var mats = Resources.FindObjectsOfTypeAll<Material>();
        foreach (var mat in mats)
        {
            if (mat != null && mat.name == assetName)
                return mat;
        }

        return null;
    }

    static Sprite FindSprite(string assetName)
    {
        var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
        foreach (var sprite in sprites)
        {
            if (sprite != null && sprite.name == assetName)
                return sprite;
        }

        return null;
    }

    static Font UiFont()
    {
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
               ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
    }
}
