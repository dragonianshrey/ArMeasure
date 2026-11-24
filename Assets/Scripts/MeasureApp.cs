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
/// v1 spatial tape measure: aims a center-screen reticle at detected planes,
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

    [SerializeField] ARRaycastManager raycastManager;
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

    readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();

    Vector3? pointA;
    Vector3? pointB;
    Vector3? currentHit;
    UnitSystem units = UnitSystem.Metric;

    void Awake()
    {
        if (arCamera == null)
            arCamera = Camera.main;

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
        if (reticle != null) reticle.gameObject.SetActive(false);
        if (labelPivot != null) labelPivot.gameObject.SetActive(false);

        RefreshUnitsButton();
        RefreshLabel();
    }

    void OnEnable()
    {
        EnhancedTouchSupport.Enable();
    }

    void OnDisable()
    {
        if (EnhancedTouchSupport.enabled)
            EnhancedTouchSupport.Disable();
    }

    void Update()
    {
        UpdateReticle();
        HandlePlaceInput();
        UpdateLineAndLabel();
    }

    void UpdateReticle()
    {
        currentHit = null;
        if (raycastManager == null || arCamera == null)
        {
            if (reticle != null) reticle.gameObject.SetActive(false);
            return;
        }

        var screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        if (raycastManager.Raycast(screenCenter, hits, TrackableType.PlaneWithinPolygon) && hits.Count > 0)
        {
            var pose = hits[0].pose;
            currentHit = pose.position;
            if (reticle != null)
            {
                reticle.SetPositionAndRotation(pose.position, pose.rotation);
                reticle.gameObject.SetActive(true);
            }
        }
        else if (reticle != null)
        {
            reticle.gameObject.SetActive(false);
        }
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
