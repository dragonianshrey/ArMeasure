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
/// Spatial tape measure with Distance, Area, and Height modes, plus capture/share.
/// Phase 1 plane overlay, reticle, and scan hint behaviour is kept.
/// </summary>
[DisallowMultipleComponent]
public partial class MeasureApp : MonoBehaviour
{
    public enum UnitSystem
    {
        Metric,
        Imperial
    }

    public enum MeasureMode
    {
        Distance,
        Area,
        Height,
        Volume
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
    [SerializeField] Button distanceModeButton;
    [SerializeField] Button areaModeButton;
    [SerializeField] Button heightModeButton;
    [SerializeField] Button shareButton;
    [SerializeField] Text modeHint;
    [SerializeField] Canvas chromeCanvas;
    [SerializeField] Material areaFillMaterial;
    [SerializeField] Material reticleMaterial;
    [SerializeField] Material snapHaloMaterial;
    [SerializeField] Material pointDotMaterial;
    [SerializeField] Material loupeMaterial;
    [SerializeField] ARAnchorManager anchorManager;
    [SerializeField] AROcclusionManager occlusionManager;

    readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
    readonly List<Chain> chains = new List<Chain>();
    readonly List<AreaShape> areas = new List<AreaShape>();
    readonly List<HeightMeasure> heights = new List<HeightMeasure>();
    readonly List<Transform> markerPool = new List<Transform>();
    readonly List<LineRenderer> linePool = new List<LineRenderer>();
    readonly List<LabelBadge> badgePool = new List<LabelBadge>();
    readonly List<MeshFilter> fillPool = new List<MeshFilter>();
    readonly List<MeasurePoint> snapBuffer = new List<MeasurePoint>();

    MaterialPropertyBlock reticleBlock;
    MaterialPropertyBlock snapBlock;
    MaterialPropertyBlock markerBlock;

    MeasureMode mode = MeasureMode.Distance;
    Chain current;
    AreaShape currentArea;
    HeightMeasure currentHeight;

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
    bool snappedToAreaStart;
    float lastPlaceTime = -10f;
    bool captureInProgress;
    Transform fillRoot;
    LineRenderer heightGuide;
    ARPlane lastHitPlane;

    Transform markerRoot;
    Transform lineRoot;
    Transform badgeRoot;

    class Chain
    {
        public readonly List<MeasurePoint> points = new List<MeasurePoint>();
    }

    class AreaShape
    {
        public readonly List<MeasurePoint> points = new List<MeasurePoint>();
        public bool closed;
        public Vector3 planeOrigin;
        public Vector3 planeNormal = Vector3.up;
    }

    class HeightMeasure
    {
        public bool hasBase;
        public bool hasTop;
        public MeasurePoint basePoint;
        public MeasurePoint topPoint;
        public Vector3 up = Vector3.up;
    }

    struct MeasurePoint
    {
        public Vector3 position;
        public Quaternion rotation;
        public AnchorBinding anchorBinding;
    }

    class LabelBadge
    {
        public Transform pivot;
        public Text text;
        public Vector2 screenOffset;
        public Vector3 anchorPosition;
    }

    void Awake()
    {
        reticleBlock = new MaterialPropertyBlock();
        snapBlock = new MaterialPropertyBlock();
        markerBlock = new MaterialPropertyBlock();

        if (arCamera == null)
            arCamera = Camera.main;
        if (planeManager == null)
            planeManager = FindFirstObjectByType<ARPlaneManager>();
        if (raycastManager == null)
            raycastManager = FindFirstObjectByType<ARRaycastManager>();
        if (anchorManager == null)
            anchorManager = FindFirstObjectByType<ARAnchorManager>();
        ConfigureOcclusionManager();

        if (undoButton != null)
            undoButton.onClick.AddListener(UndoLast);
        if (clearButton != null)
            clearButton.onClick.AddListener(ClearAll);
        if (newChainButton != null)
            newChainButton.onClick.AddListener(StartNewChain);
        if (unitsButton != null)
            unitsButton.onClick.AddListener(ToggleUnits);
        if (distanceModeButton != null)
            distanceModeButton.onClick.AddListener(() => SetMode(MeasureMode.Distance));
        if (areaModeButton != null)
            areaModeButton.onClick.AddListener(() => SetMode(MeasureMode.Area));
        if (heightModeButton != null)
            heightModeButton.onClick.AddListener(() => SetMode(MeasureMode.Height));
        if (shareButton != null)
            shareButton.onClick.AddListener(CaptureAndShare);

        if (planeManager != null)
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;

        if (chromeCanvas == null)
        {
            var canvas = GameObject.Find("MeasureCanvas");
            if (canvas != null)
                chromeCanvas = canvas.GetComponent<Canvas>();
        }

        EnsureHierarchy();
        EnsureReticleVisual();
        EnsureSnapHalo();
        EnsureMarkerTemplate();
        EnsureLineTemplates();
        EnsureHeightGuide();
        EnsureLabelTemplate();
        EnsureScanHint();
        EnsureVolumeModeButton();
        LoadHistory();
        EnsureHistoryUi();
        Shader.SetGlobalFloat(PlaneAlphaGlobal, PlaneScanAlpha);

        if (reticle != null)
        {
            reticle.gameObject.SetActive(true);
            SetReticleVisibility(0f);
        }

        RefreshUnitsButton();
        RefreshModeButtons();
        RefreshHud();
        UpdateModeHint();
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
        CancelActiveTouch();
        HideLoupe();
    }

    void OnDestroy()
    {
        appDestroying = true;
        ReleaseAllAnchors();
        CleanupLoupeResources();
        ClearLoadedThumbTextures();
    }

    void Update()
    {
        UpdateReticle();
        if (mode == MeasureMode.Height)
            UpdateHeightCursor();
        else if (mode == MeasureMode.Volume)
            UpdateVolumeCursor();
        if (!captureInProgress && !isHistoryOpen)
            HandleTouchAndDragInput();
        SyncAnchoredPoints();
        UpdateVisuals();
        ResolveLabelCollisions();
        UpdatePlaneOverlay();
        UpdateScanHint();
        UpdateModeHintPulse();
        UpdateTrackingStatus();
        if (captureClean)
            ApplyCaptureHide();
    }

    void LateUpdate()
    {
        if (captureClean)
            ApplyCaptureHide();
    }

    void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> _)
    {
        TryHideScanHint();
    }

    public void SetMode(MeasureMode next)
    {
        if (mode == next)
            return;
        CancelActiveTouch();
        ResetRaycastSmoother();
        mode = next;
        lastPlaceTime = -10f;
        RefreshModeButtons();
        UpdateModeHint();
        RefreshHud();
    }

    void RefreshModeButtons()
    {
        HighlightModeButton(distanceModeButton, mode == MeasureMode.Distance);
        HighlightModeButton(areaModeButton, mode == MeasureMode.Area);
        HighlightModeButton(heightModeButton, mode == MeasureMode.Height);
        HighlightModeButton(volumeModeButton, mode == MeasureMode.Volume);
    }

    static void HighlightModeButton(Button button, bool on)
    {
        if (button == null)
            return;
        var image = button.GetComponent<Image>();
        if (image != null)
            image.color = on ? new Color(1f, 1f, 1f, 0.22f) : new Color(1f, 1f, 1f, 0.06f);
    }

    void UpdateModeHint()
    {
        if (modeHint == null)
            return;
        if (mode == MeasureMode.Distance)
        {
            modeHint.gameObject.SetActive(false);
            return;
        }

        if (mode == MeasureMode.Volume)
        {
            int step = currentVolume != null ? currentVolume.step : 0;
            if (step >= 4)
            {
                modeHint.gameObject.SetActive(false);
                return;
            }

            modeHint.gameObject.SetActive(true);
            modeHint.text = step == 0
                ? "Tap the first corner of the box on a surface"
                : step == 1
                    ? "Tap the second corner to set length"
                    : step == 2
                        ? "Tap out to the side to set width"
                        : "Aim upward and tap to set box height";
            return;
        }

        bool started = (mode == MeasureMode.Area && currentArea != null && currentArea.points.Count > 0)
                       || (mode == MeasureMode.Height && currentHeight != null && currentHeight.hasBase);
        if (started)
        {
            modeHint.gameObject.SetActive(false);
            return;
        }

        modeHint.gameObject.SetActive(true);
        modeHint.text = mode == MeasureMode.Area
            ? "Tap points to outline an area, then close it at the first point"
            : "Tap a point on the floor, then tap the top to measure height";
    }

    void UpdateModeHintPulse()
    {
        if (modeHint == null || !modeHint.gameObject.activeSelf)
            return;
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 2.2f);
        var c = modeHint.color;
        c.a = pulse;
        modeHint.color = c;
    }

    void UpdateReticle()
    {
        currentHit = null;
        isSnapped = false;
        snappedToLast = false;
        snappedToAreaStart = false;
        if (reticle == null || arCamera == null)
            return;

        if (isDraggingPoint)
        {
            reticleVisibility = 0f;
            SetReticleVisibility(0f);
            if (snapHalo != null && snapHalo.gameObject.activeSelf)
                snapHalo.gameObject.SetActive(false);
            return;
        }

        var screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        bool hasHit = TryRaycastSurface(screenCenter, hits, out var hitPose, out var hitPlane, out bool fromDepth);

        Vector3 aimPos = default;
        Quaternion aimRot = currentHitRotation;
        if (hasHit)
        {
            aimPos = hitPose.position;
            aimRot = hitPose.rotation;
            TryHideScanHint(true);
        }

        if (TryGetSnap(screenCenter, out var snapPoint))
        {
            // Point snapping bypasses multi-frame smoothing for immediate feedback.
            aimPos = snapPoint.position;
            aimRot = snapPoint.rotation;
            hasHit = true;
            isSnapped = true;
            if (mode == MeasureMode.Distance && current != null && current.points.Count > 0
                && NearlySame(snapPoint.position, current.points[current.points.Count - 1].position))
            {
                snappedToLast = true;
            }

            if (mode == MeasureMode.Area && currentArea != null && currentArea.points.Count >= 3
                && NearlySame(snapPoint.position, currentArea.points[0].position))
            {
                snappedToAreaStart = true;
            }
        }

        if (!isSnapped)
        {
            if (hasHit)
            {
                if (fromDepth != lastHitWasDepth)
                {
                    ResetRaycastSmoother();
                    lastHitWasDepth = fromDepth;
                }
                FilterRaycastHit(aimPos, aimRot, out aimPos, out aimRot);
                ApplyAngleSnap(ref aimPos, aimRot);
            }
            else
            {
                isAngleSnapped = false;
                wasAngleSnapped = false;
                NotifyRaycastMiss();
            }
        }
        else
        {
            isAngleSnapped = false;
            wasAngleSnapped = false;
        }

        lastHitPlane = hitPlane;

        float targetVis = hasHit ? 1f : 0f;
        if ((mode == MeasureMode.Height && currentHeight != null && currentHeight.hasBase && !currentHeight.hasTop)
            || (mode == MeasureMode.Volume && currentVolume != null && currentVolume.step == 3))
            targetVis = 1f;

        reticleVisibility = Mathf.MoveTowards(reticleVisibility, targetVis, ReticleFadeSpeed * Time.deltaTime);

        if (hasHit)
        {
            currentHit = aimPos;
            currentHitRotation = aimRot;

            if (!reticleHasPose || isSnapped)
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

        snapBuffer.Clear();
        AppendDistanceSnapPoints(snapBuffer);
        AppendAreaSnapPoints(snapBuffer);
        AppendHeightSnapPoints(snapBuffer);
        AppendVolumeSnapPoints(snapBuffer);

        float best = SnapPixels * SnapPixels;
        bool found = false;
        foreach (var point in snapBuffer)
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

        return found;
    }

    void AppendDistanceSnapPoints(List<MeasurePoint> dest)
    {
        foreach (var chain in chains)
            dest.AddRange(chain.points);
    }

    void SetReticleVisibility(float visibility)
    {
        if (reticleRenderer == null)
            return;

        reticleRenderer.GetPropertyBlock(reticleBlock);
        reticleBlock.SetFloat("_Visibility", visibility);
        bool highlight = isSnapped || snappedToAreaStart || isAngleSnapped;
        reticleBlock.SetColor("_Color", highlight ? ReticleSnapColor : ReticleColor);
        reticleBlock.SetColor("_DimColor", highlight ? ReticleSnapColor : ReticleDimColor);
        reticleRenderer.SetPropertyBlock(reticleBlock);
        reticleRenderer.enabled = visibility > 0.001f;
    }

    void UpdateSnapHalo(Vector3 position, Quaternion rotation)
    {
        if (snapHalo == null)
            return;

        bool show = (isSnapped || snappedToAreaStart) && reticleVisibility > 0.05f;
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
        if (mode == MeasureMode.Distance)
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

            if (currentHit != null)
                PlaceDistancePoint(currentHit.Value, currentHitRotation);
            return;
        }

        if (mode == MeasureMode.Area)
        {
            PlaceAreaPoint();
            return;
        }

        if (mode == MeasureMode.Volume)
        {
            PlaceVolumePoint();
            return;
        }

        PlaceHeightPoint();
    }

    void PlaceDistancePoint(Vector3 position, Quaternion rotation)
    {
        if (current == null)
        {
            current = new Chain();
            chains.Add(current);
        }

        if (current.points.Count > 0 && NearlySame(current.points[current.points.Count - 1].position, position))
            return;

        var binding = CreatePointAnchor(position, rotation, lastHitPlane);
        current.points.Add(new MeasurePoint { position = position, rotation = rotation, anchorBinding = binding });
        RecordPlacementUndoStep();
        lastPlaceTime = Time.unscaledTime;
        AndroidHaptics.LightTap();
    }

    public void UndoLast()
    {
        if (TryUndoDrag())
            return;

        if (mode == MeasureMode.Area)
        {
            UndoArea();
            return;
        }

        if (mode == MeasureMode.Height)
        {
            UndoHeight();
            return;
        }

        if (mode == MeasureMode.Volume)
        {
            UndoVolume();
            return;
        }

        if (current == null || current.points.Count == 0)
        {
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

        int lastIdx = current.points.Count - 1;
        var removed = current.points[lastIdx];
        ReleasePointAnchor(ref removed);
        current.points.RemoveAt(lastIdx);
        undoSeq = Mathf.Max(0, undoSeq - 1);
        if (current.points.Count == 0)
        {
            chains.Remove(current);
            current = null;
        }

        RefreshHud();
    }

    public void ClearAll()
    {
        CancelActiveTouch();
        ClearDragUndo();
        ReleaseAllAnchors();
        chains.Clear();
        current = null;
        areas.Clear();
        currentArea = null;
        heights.Clear();
        currentHeight = null;
        volumes.Clear();
        currentVolume = null;
        lastPlaceTime = -10f;
        UpdateModeHint();
        RefreshHud();
    }

    public void StartNewChain()
    {
        if (mode == MeasureMode.Area)
        {
            StartNewArea();
            return;
        }

        if (mode == MeasureMode.Height)
        {
            StartNewHeight();
            return;
        }

        if (mode == MeasureMode.Volume)
        {
            StartNewVolume();
            return;
        }

        if (current != null && current.points.Count < 2)
        {
            ReleaseChainAnchors(current);
            chains.Remove(current);
        }

        current = new Chain();
        chains.Add(current);
        lastPlaceTime = -10f;
        RefreshHud();
    }

    public void ToggleUnits()
    {
        units = units == UnitSystem.Metric ? UnitSystem.Imperial : UnitSystem.Metric;
        RefreshUnitsButton();
        RefreshHud();
        if (isHistoryOpen)
            RebuildHistoryList();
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
        int fillCount = 0;

        DrawDistanceVisuals(ref markerCount, ref lineCount, ref badgeCount);
        DrawAreaVisuals(ref markerCount, ref lineCount, ref badgeCount, ref fillCount);
        DrawHeightVisuals(ref markerCount, ref lineCount, ref badgeCount);
        DrawVolumeVisuals(ref markerCount, ref lineCount, ref badgeCount, ref fillCount);

        for (int i = markerCount; i < markerPool.Count; i++)
            markerPool[i].gameObject.SetActive(false);
        for (int i = lineCount; i < linePool.Count; i++)
        {
            linePool[i].positionCount = 0;
            linePool[i].gameObject.SetActive(false);
        }
        for (int i = badgeCount; i < badgePool.Count; i++)
            badgePool[i].pivot.gameObject.SetActive(false);
        for (int i = fillCount; i < fillPool.Count; i++)
            fillPool[i].gameObject.SetActive(false);

        RefreshHud();
    }

    void DrawDistanceVisuals(ref int markerCount, ref int lineCount, ref int badgeCount)
    {
        foreach (var chain in chains)
        {
            for (int i = 0; i < chain.points.Count; i++)
                PlaceMarker(GetMarker(markerCount++), chain.points[i], IsDraggedDistancePoint(chain, i));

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

                for (int i = 1; i < chain.points.Count - 1; i++)
                {
                    Vector3 n = (chain.points[i].rotation * Vector3.up).normalized;
                    DrawVertexAngleBadge(chain.points[i - 1].position, chain.points[i].position, chain.points[i + 1].position, n, ref badgeCount);
                }
            }
        }

        bool showPreview = !isDraggingPoint && mode == MeasureMode.Distance
                           && current != null && current.points.Count > 0
                           && currentHit != null && !snappedToLast;
        if (showPreview)
        {
            var last = current.points[current.points.Count - 1].position;
            var aim = currentHit.Value;
            if (!NearlySame(last, aim))
            {
                previewLine.positionCount = 2;
                previewLine.SetPosition(0, last);
                previewLine.SetPosition(1, aim);
                ApplyLineWidth(previewLine, last, aim);
                PlaceBadge(GetBadge(badgeCount++), (last + aim) * 0.5f, FormatDistance(Vector3.Distance(last, aim)));
                if (isAngleSnapped && current.points.Count >= 2)
                {
                    Vector3 n = (currentHitRotation * Vector3.up).normalized;
                    DrawLiveSnapAngleBadge(current.points[current.points.Count - 2].position, last, aim, n, ref badgeCount);
                }
            }
            else
            {
                showPreview = false;
            }
        }

        if (!showPreview && previewLine != null && mode != MeasureMode.Area)
            previewLine.positionCount = 0;
    }

    void RefreshHud()
    {
        if (totalLabel == null)
            return;

        var host = totalHost != null
            ? totalHost
            : (totalLabel.transform.parent != null && totalLabel.transform.parent.name.Contains("Total")
                ? totalLabel.transform.parent.gameObject
                : totalLabel.gameObject);

        string text = null;
        if (mode == MeasureMode.Distance)
            text = FormatDistanceHud();
        else if (mode == MeasureMode.Area)
            text = FormatAreaHud();
        else if (mode == MeasureMode.Height)
            text = FormatHeightHud();
        else
            text = FormatVolumeHud();

        bool any = !string.IsNullOrEmpty(text);
        host.SetActive(any);
        totalLabel.text = any ? text : "";
        RefreshHistoryTopPills();
    }

    string FormatDistanceHud()
    {
        if (current == null || current.points.Count == 0)
            return null;

        float meters = 0f;
        for (int i = 1; i < current.points.Count; i++)
            meters += Vector3.Distance(current.points[i - 1].position, current.points[i].position);

        if (currentHit != null && !snappedToLast && current.points.Count > 0)
        {
            float live = Vector3.Distance(current.points[current.points.Count - 1].position, currentHit.Value);
            if (live > DuplicateEpsilon)
                meters += live;
        }

        bool any = current.points.Count > 1
                   || (currentHit != null && current.points.Count > 0 && !snappedToLast);
        if (!any)
            return null;
        return "Total  " + FormatDistance(meters);
    }

    void PlaceMarker(Transform marker, MeasurePoint point, bool highlighted = false)
    {
        var mr = marker.GetComponent<MeshRenderer>();
        if (mr != null && markerBlock != null)
        {
            mr.GetPropertyBlock(markerBlock);
            markerBlock.SetColor("_Color", highlighted ? ReticleSnapColor : Color.white);
            mr.SetPropertyBlock(markerBlock);
        }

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

        float targetPixels = highlighted ? MarkerPixels * 1.45f : MarkerPixels;
        float size = Mathf.Clamp(WorldSizeForPixels(point.position, targetPixels), MarkerMinWorld, MarkerMaxWorld);
        marker.localScale = Vector3.one * size;
        marker.position = point.position + arCamera.transform.forward * -0.003f;
        marker.gameObject.SetActive(true);
    }

    void PlaceBadge(LabelBadge badge, Vector3 mid, string text, bool isAngle = false)
    {
        if (arCamera != null)
        {
            mid += Vector3.up * (isAngle ? 0.02f : 0.03f);
            mid -= arCamera.transform.forward * 0.01f;
        }

        badge.pivot.position = mid;
        badge.anchorPosition = mid;
        badge.pivot.gameObject.SetActive(true);
        if (badge.text != null)
        {
            badge.text.text = text;
            badge.text.color = isAngle ? AngleTextColor : Color.white;
        }

        if (arCamera != null)
        {
            var toCamera = badge.pivot.position - arCamera.transform.position;
            if (toCamera.sqrMagnitude > 0.0001f)
                badge.pivot.rotation = Quaternion.LookRotation(toCamera, arCamera.transform.up);

            float px = isAngle ? LabelHeightPixels * 0.72f : LabelHeightPixels;
            float worldHeight = WorldSizeForPixels(mid, px);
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

    string FormatArea(float squareMeters)
    {
        if (units == UnitSystem.Metric)
        {
            if (squareMeters < 0.1f)
                return $"{squareMeters:0.000} m²";
            return $"{squareMeters:0.00} m²";
        }

        const float squareMetersToSquareFeet = 10.76391041671f;
        float sqft = squareMeters * squareMetersToSquareFeet;
        if (sqft < 0.1f)
            return $"{sqft:0.000} ft²";
        return $"{sqft:0.00} ft²";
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

    static bool NearlySame(Vector3 a, Vector3 b)
    {
        return (a - b).sqrMagnitude < DuplicateEpsilon * DuplicateEpsilon;
    }

    bool HasAnyPoint()
    {
        for (int i = 0; i < chains.Count; i++)
        {
            if (chains[i].points.Count > 0)
                return true;
        }

        for (int i = 0; i < areas.Count; i++)
        {
            if (areas[i].points.Count > 0)
                return true;
        }

        for (int i = 0; i < heights.Count; i++)
        {
            if (heights[i].hasBase)
                return true;
        }

        for (int i = 0; i < volumes.Count; i++)
        {
            if (volumes[i].step > 0)
                return true;
        }

        return false;
    }

    void UpdatePlaneOverlay()
    {
        float target = HasAnyPoint() ? PlanePlacedAlpha : PlaneScanAlpha;
        planeOverlayAlpha = Mathf.MoveTowards(planeOverlayAlpha, target, PlaneFadeSpeed * Time.deltaTime);
        Shader.SetGlobalFloat(PlaneAlphaGlobal, planeOverlayAlpha);
    }

    static Font UiFont()
    {
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
               ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
    }
}
