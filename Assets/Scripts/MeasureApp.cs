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
/// Spatial tape measure: aims a center-screen reticle at detected planes,
/// then places two points on tap and shows the distance between them.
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
    const float ReticleLerpSpeed = 14f;
    const float ReticleFadeSpeed = 10f;
    const float PlaneScanAlpha = 1f;
    const float PlanePlacedAlpha = 0.2f;
    const float PlaneFadeSpeed = 5f;
    const string PlaneAlphaGlobal = "_PlaneOverlayAlpha";

    [SerializeField] ARRaycastManager raycastManager;
    [SerializeField] ARPlaneManager planeManager;
    [SerializeField] Camera arCamera;
    [SerializeField] Transform reticle;
    [SerializeField] Transform pointAMarker;
    [SerializeField] Transform pointBMarker;
    [SerializeField] LineRenderer measureLine;
    [SerializeField] Text distanceLabel;
    [SerializeField] Transform labelPivot;
    [SerializeField] Button undoButton;
    [SerializeField] Button clearButton;
    [SerializeField] Button unitsButton;
    [SerializeField] Text unitsButtonLabel;
    [SerializeField] Text scanHint;

    readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
    MaterialPropertyBlock reticleBlock;

    Vector3? pointA;
    Vector3? pointB;
    Vector3? currentHit;
    Quaternion currentHitRotation = Quaternion.identity;
    UnitSystem units = UnitSystem.Metric;

    bool reticleHasPose;
    float reticleVisibility;
    bool scanHintHidden;
    float planeOverlayAlpha = PlaneScanAlpha;
    MeshRenderer reticleRenderer;

    void Awake()
    {
        reticleBlock = new MaterialPropertyBlock();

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
        if (unitsButton != null)
            unitsButton.onClick.AddListener(ToggleUnits);

        if (pointAMarker != null) pointAMarker.gameObject.SetActive(false);
        if (pointBMarker != null) pointBMarker.gameObject.SetActive(false);
        if (measureLine != null)
        {
            measureLine.positionCount = 0;
            measureLine.useWorldSpace = true;
        }
        if (labelPivot != null) labelPivot.gameObject.SetActive(false);

        if (planeManager != null)
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;

        EnsureReticleVisual();
        EnsureScanHint();
        Shader.SetGlobalFloat(PlaneAlphaGlobal, PlaneScanAlpha);

        if (reticle != null)
        {
            reticle.gameObject.SetActive(true);
            SetReticleVisibility(0f);
        }

        RefreshUnitsButton();
        RefreshLabel();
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
        UpdateLineAndLabel();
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
        if (raycastManager == null || arCamera == null || reticle == null)
            return;

        var screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        bool hasHit = raycastManager.Raycast(screenCenter, hits, TrackableType.PlaneWithinPolygon) && hits.Count > 0;

        float targetVis = hasHit ? 1f : 0f;
        reticleVisibility = Mathf.MoveTowards(reticleVisibility, targetVis, ReticleFadeSpeed * Time.deltaTime);

        if (hasHit)
        {
            var pose = hits[0].pose;
            currentHit = pose.position;
            currentHitRotation = pose.rotation;

            if (!reticleHasPose)
            {
                reticle.SetPositionAndRotation(pose.position, pose.rotation);
                reticleHasPose = true;
            }
            else
            {
                float t = 1f - Mathf.Exp(-ReticleLerpSpeed * Time.deltaTime);
                reticle.position = Vector3.Lerp(reticle.position, pose.position, t);
                reticle.rotation = Quaternion.Slerp(reticle.rotation, pose.rotation, t);
            }

            // Constant on-screen size: scale world diameter with distance from the camera.
            float distance = Vector3.Distance(arCamera.transform.position, pose.position);
            float worldHeight = 2f * distance * Mathf.Tan(arCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float worldDiameter = worldHeight * (ReticlePixels / Mathf.Max(Screen.height, 1));
            reticle.localScale = Vector3.one * Mathf.Max(worldDiameter, 0.01f);
            // Sit a sliver above the plane so the ring does not z-fight.
            reticle.position += pose.up * 0.003f;
        }

        SetReticleVisibility(reticleVisibility);
        if (reticleVisibility <= 0.001f && !hasHit)
            reticleHasPose = false;
    }

    void SetReticleVisibility(float visibility)
    {
        if (reticleRenderer == null)
            return;

        reticleRenderer.GetPropertyBlock(reticleBlock);
        reticleBlock.SetFloat("_Visibility", visibility);
        reticleRenderer.SetPropertyBlock(reticleBlock);
        reticleRenderer.enabled = visibility > 0.001f;
    }

    void EnsureReticleVisual()
    {
        if (reticle == null)
            return;

        // Replace the v1 cylinder disc with a unit XZ quad so the ring shader sits flat on the plane.
        var filter = reticle.GetComponent<MeshFilter>();
        reticleRenderer = reticle.GetComponent<MeshRenderer>();
        if (filter == null)
            filter = reticle.gameObject.AddComponent<MeshFilter>();
        if (reticleRenderer == null)
            reticleRenderer = reticle.gameObject.AddComponent<MeshRenderer>();

        var collider = reticle.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);

        // Unit quad in XZ so local Y stays the plane normal from the AR hit pose.
        filter.sharedMesh = CreateXzQuadMesh();
        reticle.localRotation = Quaternion.identity;

        var mat = Resources.Load<Material>("ReticleRing");
        if (mat == null)
            mat = FindMaterial("ReticleRing");
        if (mat != null)
            reticleRenderer.sharedMaterial = mat;

        reticleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        reticleRenderer.receiveShadows = false;
        reticle.gameObject.SetActive(true);
    }

    static Mesh CreateXzQuadMesh()
    {
        var mesh = new Mesh { name = "ReticleQuad" };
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

    void EnsureScanHint()
    {
        if (scanHint != null)
            return;

        var canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
            return;

        var go = new GameObject("ScanHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Outline));
        go.transform.SetParent(canvas.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.08f, 0.72f);
        rt.anchorMax = new Vector2(0.92f, 0.88f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        scanHint = go.GetComponent<Text>();
        scanHint.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                        ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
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

        // Gentle pulse so the hint is noticeable while scanning.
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
        float target = pointA != null ? PlanePlacedAlpha : PlaneScanAlpha;
        planeOverlayAlpha = Mathf.MoveTowards(planeOverlayAlpha, target, PlaneFadeSpeed * Time.deltaTime);
        Shader.SetGlobalFloat(PlaneAlphaGlobal, planeOverlayAlpha);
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
                    PlacePoint(currentHit.Value);
                    return;
                }
            }
        }
        else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !IsPointerOverUi(-1))
        {
            PlacePoint(currentHit.Value);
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

    void PlacePoint(Vector3 position)
    {
        if (pointA == null)
        {
            pointA = position;
            ShowMarker(pointAMarker, position);
        }
        else if (pointB == null)
        {
            pointB = position;
            ShowMarker(pointBMarker, position);
        }
        else
        {
            // A and B already placed: start a new measurement from this tap.
            ClearAll();
            pointA = position;
            ShowMarker(pointAMarker, position);
        }

        RefreshLabel();
    }

    static void ShowMarker(Transform marker, Vector3 position)
    {
        if (marker == null) return;
        marker.position = position;
        marker.gameObject.SetActive(true);
    }

    public void UndoLast()
    {
        if (pointB != null)
        {
            pointB = null;
            if (pointBMarker != null) pointBMarker.gameObject.SetActive(false);
        }
        else if (pointA != null)
        {
            pointA = null;
            if (pointAMarker != null) pointAMarker.gameObject.SetActive(false);
        }

        RefreshLabel();
    }

    public void ClearAll()
    {
        pointA = null;
        pointB = null;
        if (pointAMarker != null) pointAMarker.gameObject.SetActive(false);
        if (pointBMarker != null) pointBMarker.gameObject.SetActive(false);
        RefreshLabel();
    }

    public void ToggleUnits()
    {
        units = units == UnitSystem.Metric ? UnitSystem.Imperial : UnitSystem.Metric;
        RefreshUnitsButton();
        RefreshLabel();
    }

    void RefreshUnitsButton()
    {
        if (unitsButtonLabel != null)
            unitsButtonLabel.text = units == UnitSystem.Metric ? "Metric" : "Imperial";
    }

    void UpdateLineAndLabel()
    {
        var hasSegment = pointA != null && pointB != null;
        if (measureLine != null)
        {
            if (hasSegment)
            {
                measureLine.positionCount = 2;
                measureLine.SetPosition(0, pointA.Value);
                measureLine.SetPosition(1, pointB.Value);
            }
            else
            {
                measureLine.positionCount = 0;
            }
        }

        if (labelPivot == null)
            return;

        if (!hasSegment)
        {
            labelPivot.gameObject.SetActive(false);
            return;
        }

        var mid = (pointA.Value + pointB.Value) * 0.5f;
        // Lift the label slightly so it does not sit inside the plane.
        mid += Vector3.up * 0.04f;
        labelPivot.position = mid;
        labelPivot.gameObject.SetActive(true);

        if (arCamera != null)
        {
            var toCamera = labelPivot.position - arCamera.transform.position;
            if (toCamera.sqrMagnitude > 0.0001f)
                labelPivot.rotation = Quaternion.LookRotation(toCamera, Vector3.up);
        }
    }

    void RefreshLabel()
    {
        if (distanceLabel == null)
            return;

        if (pointA == null || pointB == null)
        {
            distanceLabel.text = "";
            return;
        }

        distanceLabel.text = FormatDistance(Vector3.Distance(pointA.Value, pointB.Value));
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
}
