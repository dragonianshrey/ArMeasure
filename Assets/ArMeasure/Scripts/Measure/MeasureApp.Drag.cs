using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

public partial class MeasureApp
{
    const float DragGrabRadiusPixels = 68f;
    const float DragSlopPixels = 14f;
    const float DragHoldSeconds = 0.22f;
    const float TapMaxMovePixels = 28f;
    const float TapMaxHoldSeconds = 0.35f;
    const float DragMinHeightMeters = 0.02f;

    enum DragKind
    {
        None,
        Distance,
        Area,
        HeightBase,
        HeightTop
    }

    struct DragTarget
    {
        public DragKind kind;
        public Chain chain;
        public AreaShape area;
        public HeightMeasure height;
        public int pointIndex;
    }

    struct DragUndoRecord
    {
        public int seq;
        public DragTarget target;
        public MeasurePoint beforePoint;
        public MeasurePoint beforeTopPoint;
        public bool beforeHasTop;
        public Vector3 beforePlaneOrigin;
        public Vector3 beforePlaneNormal;
    }

    readonly List<ARRaycastHit> dragHits = new List<ARRaycastHit>();
    readonly Stack<DragUndoRecord> dragUndoStack = new Stack<DragUndoRecord>();
    int undoSeq;

    int trackedFingerId = -1;
    bool trackingMouse;
    Vector2 touchStartPos;
    float touchStartTime;
    bool touchMoved;
    bool isDraggingPoint;
    DragTarget pendingDragTarget;
    DragTarget activeDragTarget;

    MeasurePoint dragStartPoint;
    MeasurePoint dragStartTopPoint;
    bool dragStartHasTop;
    Vector3 dragStartPlaneOrigin;
    Vector3 dragStartPlaneNormal = Vector3.up;
    Vector3 dragFallbackNormal = Vector3.up;
    ARPlane dragCurrentPlane;

    void RecordPlacementUndoStep()
    {
        undoSeq++;
    }

    void ClearDragUndo()
    {
        dragUndoStack.Clear();
        undoSeq = 0;
    }

    bool TryUndoDrag()
    {
        while (dragUndoStack.Count > 0)
        {
            var top = dragUndoStack.Peek();
            if (top.seq != undoSeq)
                return false;

            dragUndoStack.Pop();
            if (RestoreDragRecord(top, true))
            {
                undoSeq = Mathf.Max(0, undoSeq - 1);
                AndroidHaptics.LightTap();
                UpdateModeHint();
                RefreshHud();
                return true;
            }
        }

        return false;
    }

    bool RestoreDragRecord(DragUndoRecord rec, bool reanchor)
    {
        switch (rec.target.kind)
        {
            case DragKind.Distance:
                if (rec.target.chain == null || !chains.Contains(rec.target.chain))
                    return false;
                if (rec.target.pointIndex < 0 || rec.target.pointIndex >= rec.target.chain.points.Count)
                    return false;
                {
                    var restored = rec.beforePoint;
                    if (reanchor)
                    {
                        var cur = rec.target.chain.points[rec.target.pointIndex];
                        ReleasePointAnchor(ref cur);
                        restored.anchorBinding = CreatePointAnchor(restored.position, restored.rotation, null);
                    }
                    rec.target.chain.points[rec.target.pointIndex] = restored;
                }
                return true;

            case DragKind.Area:
                if (rec.target.area == null || !areas.Contains(rec.target.area))
                    return false;
                if (rec.target.pointIndex < 0 || rec.target.pointIndex >= rec.target.area.points.Count)
                    return false;
                {
                    var restored = rec.beforePoint;
                    if (reanchor)
                    {
                        var cur = rec.target.area.points[rec.target.pointIndex];
                        ReleasePointAnchor(ref cur);
                        restored.anchorBinding = CreatePointAnchor(restored.position, restored.rotation, null);
                    }
                    rec.target.area.points[rec.target.pointIndex] = restored;
                    rec.target.area.planeOrigin = rec.beforePlaneOrigin;
                    rec.target.area.planeNormal = rec.beforePlaneNormal;
                }
                return true;

            case DragKind.HeightBase:
                if (rec.target.height == null || !heights.Contains(rec.target.height) || !rec.target.height.hasBase)
                    return false;
                {
                    var restored = rec.beforePoint;
                    if (reanchor)
                    {
                        ReleasePointAnchor(ref rec.target.height.basePoint);
                        restored.anchorBinding = CreatePointAnchor(restored.position, restored.rotation, null);
                    }
                    rec.target.height.basePoint = restored;
                    if (rec.beforeHasTop && rec.target.height.hasTop)
                        rec.target.height.topPoint = rec.beforeTopPoint;
                }
                return true;

            case DragKind.HeightTop:
                if (rec.target.height == null || !heights.Contains(rec.target.height) || !rec.target.height.hasTop)
                    return false;
                rec.target.height.topPoint = rec.beforePoint;
                return true;

            default:
                return false;
        }
    }

    void HandleTouchAndDragInput()
    {
        if (Touch.activeTouches.Count > 0)
        {
            if (trackingMouse)
                CancelActiveTouch();

            if (trackedFingerId < 0)
            {
                foreach (var touch in Touch.activeTouches)
                {
                    if (touch.phase == UnityEngine.InputSystem.TouchPhase.Began && !IsPointerOverUi(touch.finger.index))
                    {
                        BeginTrackedPointer(touch.finger.index, false, touch.screenPosition);
                        break;
                    }
                }
            }
            else
            {
                bool found = false;
                foreach (var touch in Touch.activeTouches)
                {
                    if (touch.finger.index != trackedFingerId)
                        continue;

                    found = true;
                    if (touch.phase == UnityEngine.InputSystem.TouchPhase.Moved
                        || touch.phase == UnityEngine.InputSystem.TouchPhase.Stationary)
                    {
                        ContinueTrackedPointer(touch.screenPosition);
                    }
                    else if (touch.phase == UnityEngine.InputSystem.TouchPhase.Ended)
                    {
                        EndTrackedPointer(false);
                    }
                    else if (touch.phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                    {
                        EndTrackedPointer(true);
                    }
                    break;
                }

                if (!found)
                    EndTrackedPointer(true);
            }

            return;
        }

        if (trackedFingerId >= 0 && !trackingMouse)
            EndTrackedPointer(true);

        if (Mouse.current == null)
            return;

        Vector2 mousePos = Mouse.current.position.ReadValue();
        if (!trackingMouse)
        {
            if (Mouse.current.leftButton.wasPressedThisFrame && !IsPointerOverUi(-1))
                BeginTrackedPointer(-1, true, mousePos);
        }
        else
        {
            if (Mouse.current.leftButton.isPressed)
                ContinueTrackedPointer(mousePos);
            else
                EndTrackedPointer(false);
        }
    }

    void CancelActiveTouch()
    {
        if (isDraggingPoint)
            EndPointDrag(true);
        trackedFingerId = -1;
        trackingMouse = false;
        pendingDragTarget = default;
        touchMoved = false;
    }

    void BeginTrackedPointer(int fingerId, bool isMouse, Vector2 screenPos)
    {
        trackedFingerId = fingerId;
        trackingMouse = isMouse;
        touchStartPos = screenPos;
        touchStartTime = Time.unscaledTime;
        touchMoved = false;
        isDraggingPoint = false;

        if (!TryFindNearestPlacedPoint(screenPos, DragGrabRadiusPixels, out pendingDragTarget))
            pendingDragTarget = default;
    }

    void ContinueTrackedPointer(Vector2 screenPos)
    {
        float dist = Vector2.Distance(screenPos, touchStartPos);
        float held = Time.unscaledTime - touchStartTime;

        if (!isDraggingPoint && pendingDragTarget.kind != DragKind.None)
        {
            if (dist >= DragSlopPixels || held >= DragHoldSeconds)
                StartPointDrag(pendingDragTarget, screenPos);
        }

        if (isDraggingPoint)
        {
            UpdatePointDrag(screenPos);
        }
        else if (dist >= TapMaxMovePixels)
        {
            touchMoved = true;
        }
    }

    void EndTrackedPointer(bool canceled)
    {
        if (isDraggingPoint)
        {
            EndPointDrag(canceled);
        }
        else if (!canceled)
        {
            float held = Time.unscaledTime - touchStartTime;
            bool canPlace = currentHit != null
                            || (mode == MeasureMode.Height && currentHeight != null && currentHeight.hasBase && !currentHeight.hasTop)
                            || (mode == MeasureMode.Volume && currentVolume != null && currentVolume.step == 3);
            if (!touchMoved && held < TapMaxHoldSeconds && canPlace)
                OnPlaceTap();
        }

        trackedFingerId = -1;
        trackingMouse = false;
        pendingDragTarget = default;
        touchMoved = false;
    }

    bool TryFindNearestPlacedPoint(Vector2 screenPos, float maxPixels, out DragTarget bestTarget)
    {
        bestTarget = default;
        if (arCamera == null)
            return false;

        float bestDistSq = maxPixels * maxPixels;
        bool found = false;

        for (int c = 0; c < chains.Count; c++)
        {
            var chain = chains[c];
            for (int i = 0; i < chain.points.Count; i++)
            {
                if (CheckScreenDist(chain.points[i].position, screenPos, ref bestDistSq))
                {
                    bestTarget = new DragTarget { kind = DragKind.Distance, chain = chain, pointIndex = i };
                    found = true;
                }
            }
        }

        for (int a = 0; a < areas.Count; a++)
        {
            var area = areas[a];
            for (int i = 0; i < area.points.Count; i++)
            {
                if (CheckScreenDist(area.points[i].position, screenPos, ref bestDistSq))
                {
                    bestTarget = new DragTarget { kind = DragKind.Area, area = area, pointIndex = i };
                    found = true;
                }
            }
        }

        for (int h = 0; h < heights.Count; h++)
        {
            var height = heights[h];
            if (height.hasBase && CheckScreenDist(height.basePoint.position, screenPos, ref bestDistSq))
            {
                bestTarget = new DragTarget { kind = DragKind.HeightBase, height = height };
                found = true;
            }

            if (height.hasTop && CheckScreenDist(height.topPoint.position, screenPos, ref bestDistSq))
            {
                bestTarget = new DragTarget { kind = DragKind.HeightTop, height = height };
                found = true;
            }
        }

        return found;
    }

    bool CheckScreenDist(Vector3 worldPos, Vector2 screenPos, ref float bestDistSq)
    {
        var sp = arCamera.WorldToScreenPoint(worldPos);
        if (sp.z <= 0f)
            return false;

        float dx = sp.x - screenPos.x;
        float dy = sp.y - screenPos.y;
        float d2 = dx * dx + dy * dy;
        if (d2 < bestDistSq)
        {
            bestDistSq = d2;
            return true;
        }

        return false;
    }

    void StartPointDrag(DragTarget target, Vector2 screenPos)
    {
        activeDragTarget = target;
        isDraggingPoint = true;

        dragCurrentPlane = null;
        dragStartPoint = GetDragTargetPoint(target);
        dragFallbackNormal = (dragStartPoint.rotation * Vector3.up).normalized;
        if (dragFallbackNormal.sqrMagnitude < 0.01f)
            dragFallbackNormal = Vector3.up;

        if (target.kind == DragKind.Area && target.area != null)
        {
            dragStartPlaneOrigin = target.area.planeOrigin;
            dragStartPlaneNormal = target.area.planeNormal;
            if (dragStartPlaneNormal.sqrMagnitude > 0.01f)
                dragFallbackNormal = dragStartPlaneNormal.normalized;
        }
        else if (target.kind == DragKind.HeightBase && target.height != null)
        {
            dragStartHasTop = target.height.hasTop;
            dragStartTopPoint = target.height.topPoint;
            dragFallbackNormal = target.height.up.sqrMagnitude > 0.01f ? target.height.up.normalized : Vector3.up;
        }

        reticleVisibility = 0f;
        SetReticleVisibility(0f);
        if (snapHalo != null && snapHalo.gameObject.activeSelf)
            snapHalo.gameObject.SetActive(false);
        AndroidHaptics.LightTap();
        UpdatePointDrag(screenPos);
    }

    void UpdatePointDrag(Vector2 screenPos)
    {
        if (!isDraggingPoint || arCamera == null)
            return;

        switch (activeDragTarget.kind)
        {
            case DragKind.Distance:
                if (TryRaycastDragSurface(screenPos, dragStartPoint.position, dragFallbackNormal, out var dPos, out var dRot))
                {
                    var chain = activeDragTarget.chain;
                    if (chain != null && activeDragTarget.pointIndex >= 0 && activeDragTarget.pointIndex < chain.points.Count)
                        chain.points[activeDragTarget.pointIndex] = new MeasurePoint { position = dPos, rotation = dRot, anchorBinding = dragStartPoint.anchorBinding };
                }
                break;

            case DragKind.Area:
                var area = activeDragTarget.area;
                if (area != null && activeDragTarget.pointIndex >= 0 && activeDragTarget.pointIndex < area.points.Count)
                {
                    Vector3 planeOrigin = area.points.Count >= 3 ? area.planeOrigin : dragStartPoint.position;
                    Vector3 planeNormal = area.planeNormal.sqrMagnitude > 0.01f ? area.planeNormal : dragFallbackNormal;
                    if (TryRaycastDragSurface(screenPos, planeOrigin, planeNormal, out var aPos, out var aRot))
                    {
                        if (area.points.Count >= 3)
                            aPos = ProjectOnPlane(aPos, planeOrigin, planeNormal);
                        area.points[activeDragTarget.pointIndex] = new MeasurePoint { position = aPos, rotation = aRot, anchorBinding = dragStartPoint.anchorBinding };
                        if (area.points.Count >= 3)
                            RecalculateAreaPlane(area);
                    }
                }
                break;

            case DragKind.HeightBase:
                var hBase = activeDragTarget.height;
                if (hBase != null && hBase.hasBase)
                {
                    Vector3 up = hBase.up.sqrMagnitude > 0.01f ? hBase.up.normalized : Vector3.up;
                    if (TryRaycastDragSurface(screenPos, dragStartPoint.position, up, out var bPos, out var bRot))
                    {
                        hBase.basePoint = new MeasurePoint { position = bPos, rotation = bRot, anchorBinding = dragStartPoint.anchorBinding };
                        if (hBase.hasTop)
                        {
                            float s = Mathf.Max(DragMinHeightMeters, Vector3.Dot(dragStartTopPoint.position - bPos, up));
                            hBase.topPoint = new MeasurePoint
                            {
                                position = bPos + up * s,
                                rotation = Quaternion.FromToRotation(Vector3.up, up)
                            };
                        }
                    }
                }
                break;

            case DragKind.HeightTop:
                var hTop = activeDragTarget.height;
                if (hTop != null && hTop.hasBase && hTop.hasTop)
                {
                    Vector3 up = hTop.up.sqrMagnitude > 0.01f ? hTop.up.normalized : Vector3.up;
                    var ray = arCamera.ScreenPointToRay(screenPos);
                    if (ClosestPointOnLines(ray.origin, ray.direction, hTop.basePoint.position, up, out _, out float s))
                    {
                        s = Mathf.Max(DragMinHeightMeters, s);
                        hTop.topPoint = new MeasurePoint
                        {
                            position = hTop.basePoint.position + up * s,
                            rotation = Quaternion.FromToRotation(Vector3.up, up)
                        };
                    }
                }
                break;
        }

        Vector3 currentWorld = GetDragTargetPoint(activeDragTarget).position;
        Vector3 sp = arCamera.WorldToScreenPoint(currentWorld);
        if (sp.z > 0f)
            ShowLoupeAt(new Vector2(sp.x, sp.y));
        else
            ShowLoupeAt(screenPos);
    }

    bool TryRaycastDragSurface(Vector2 screenPos, Vector3 fallbackOrigin, Vector3 fallbackNormal, out Vector3 pos, out Quaternion rot)
    {
        if (TryRaycastSurface(screenPos, dragHits, out var pose, out var hitPlane, out _))
        {
            pos = pose.position;
            rot = pose.rotation;
            dragCurrentPlane = hitPlane;
            return true;
        }

        dragCurrentPlane = null;
        if (arCamera != null)
        {
            Vector3 n = fallbackNormal.sqrMagnitude > 0.01f ? fallbackNormal.normalized : Vector3.up;
            var plane = new Plane(n, fallbackOrigin);
            var ray = arCamera.ScreenPointToRay(screenPos);
            if (plane.Raycast(ray, out float enter) && enter > 0.05f && enter < 20f)
            {
                pos = ray.GetPoint(enter);
                rot = Quaternion.FromToRotation(Vector3.up, n);
                return true;
            }
        }

        pos = fallbackOrigin;
        rot = Quaternion.identity;
        return false;
    }

    void EndPointDrag(bool canceled)
    {
        if (!isDraggingPoint)
            return;

        var record = new DragUndoRecord
        {
            target = activeDragTarget,
            beforePoint = dragStartPoint,
            beforeTopPoint = dragStartTopPoint,
            beforeHasTop = dragStartHasTop,
            beforePlaneOrigin = dragStartPlaneOrigin,
            beforePlaneNormal = dragStartPlaneNormal
        };

        if (canceled)
        {
            RestoreDragRecord(record, false);
        }
        else
        {
            var afterPoint = GetDragTargetPoint(activeDragTarget);
            if (Vector3.Distance(dragStartPoint.position, afterPoint.position) > 0.0005f)
            {
                // Replace old anchor with a fresh anchor at the new dragged pose.
                if (activeDragTarget.kind != DragKind.HeightTop)
                {
                    ReleaseAnchorBinding(dragStartPoint.anchorBinding);
                    var freshBinding = CreatePointAnchor(afterPoint.position, afterPoint.rotation, dragCurrentPlane);
                    SetDragTargetAnchor(activeDragTarget, freshBinding);
                }

                record.beforePoint.anchorBinding = null;
                undoSeq++;
                record.seq = undoSeq;
                dragUndoStack.Push(record);
            }

            AndroidHaptics.LightTap();
        }

        dragCurrentPlane = null;

        isDraggingPoint = false;
        activeDragTarget = default;
        HideLoupe();
        ResetRaycastSmoother();
        RefreshHud();
    }

    void SetDragTargetAnchor(DragTarget target, AnchorBinding binding)
    {
        switch (target.kind)
        {
            case DragKind.Distance:
                if (target.chain != null && target.pointIndex >= 0 && target.pointIndex < target.chain.points.Count)
                {
                    var p = target.chain.points[target.pointIndex];
                    p.anchorBinding = binding;
                    target.chain.points[target.pointIndex] = p;
                }
                break;
            case DragKind.Area:
                if (target.area != null && target.pointIndex >= 0 && target.pointIndex < target.area.points.Count)
                {
                    var p = target.area.points[target.pointIndex];
                    p.anchorBinding = binding;
                    target.area.points[target.pointIndex] = p;
                }
                break;
            case DragKind.HeightBase:
                if (target.height != null && target.height.hasBase)
                    target.height.basePoint.anchorBinding = binding;
                break;
        }
    }

    MeasurePoint GetDragTargetPoint(DragTarget target)
    {
        switch (target.kind)
        {
            case DragKind.Distance:
                if (target.chain != null && target.pointIndex >= 0 && target.pointIndex < target.chain.points.Count)
                    return target.chain.points[target.pointIndex];
                break;
            case DragKind.Area:
                if (target.area != null && target.pointIndex >= 0 && target.pointIndex < target.area.points.Count)
                    return target.area.points[target.pointIndex];
                break;
            case DragKind.HeightBase:
                if (target.height != null)
                    return target.height.basePoint;
                break;
            case DragKind.HeightTop:
                if (target.height != null)
                    return target.height.topPoint;
                break;
        }

        return default;
    }

    bool IsDraggedDistancePoint(Chain chain, int index)
    {
        return isDraggingPoint
               && activeDragTarget.kind == DragKind.Distance
               && activeDragTarget.chain == chain
               && activeDragTarget.pointIndex == index;
    }

    bool IsDraggedAreaPoint(AreaShape area, int index)
    {
        return isDraggingPoint
               && activeDragTarget.kind == DragKind.Area
               && activeDragTarget.area == area
               && activeDragTarget.pointIndex == index;
    }

    bool IsDraggedHeightPoint(HeightMeasure height, bool isTop)
    {
        return isDraggingPoint
               && activeDragTarget.height == height
               && activeDragTarget.kind == (isTop ? DragKind.HeightTop : DragKind.HeightBase);
    }
}
