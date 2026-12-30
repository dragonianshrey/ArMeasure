using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public partial class MeasureApp
{
    void AppendHeightSnapPoints(List<MeasurePoint> dest)
    {
        foreach (var height in heights)
        {
            if (height.hasBase)
                dest.Add(height.basePoint);
            if (height.hasTop)
                dest.Add(height.topPoint);
        }
    }

    void UpdateHeightCursor()
    {
        if (isDraggingPoint)
            return;

        if (currentHeight == null || !currentHeight.hasBase || currentHeight.hasTop)
        {
            if (heightGuide != null && (mode != MeasureMode.Height || currentHeight == null || currentHeight.hasTop))
                heightGuide.positionCount = 0;
            return;
        }

        if (!TrySampleHeight(currentHeight, out var topPos))
            return;

        var topRot = Quaternion.FromToRotation(Vector3.up, currentHeight.up);
        currentHit = topPos;
        currentHitRotation = topRot;

        if (reticle != null)
        {
            if (!reticleHasPose)
            {
                reticle.SetPositionAndRotation(topPos, topRot);
                reticleHasPose = true;
            }
            else
            {
                float t = 1f - Mathf.Exp(-ReticleLerpSpeed * Time.deltaTime);
                reticle.position = Vector3.Lerp(reticle.position, topPos, t);
                reticle.rotation = Quaternion.Slerp(reticle.rotation, topRot, t);
            }

            float worldDiameter = Mathf.Max(WorldSizeForPixels(topPos, ReticlePixels), 0.01f);
            reticle.localScale = Vector3.one * worldDiameter;
            reticle.position += currentHeight.up * 0.003f;
            reticleVisibility = Mathf.MoveTowards(reticleVisibility, 1f, ReticleFadeSpeed * Time.deltaTime);
            SetReticleVisibility(reticleVisibility);
        }
    }

    bool TrySampleHeight(HeightMeasure height, out Vector3 topPos)
    {
        topPos = height.basePoint.position;
        var origin = height.basePoint.position;
        var up = height.up;

        float sFromHit = float.NaN;
        if (hits.Count > 0)
            sFromHit = Vector3.Dot(hits[0].pose.position - origin, up);

        float sFromRay = float.NaN;
        if (arCamera != null)
        {
            var ray = arCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (ClosestPointOnLines(ray.origin, ray.direction, origin, up, out _, out float sRay))
                sFromRay = sRay;
        }

        float s;
        if (!float.IsNaN(sFromHit) && IsVerticalishPlane(hits[0].trackable as ARPlane, hits[0].pose.up))
            s = sFromHit;
        else if (!float.IsNaN(sFromHit))
            s = sFromHit;
        else if (!float.IsNaN(sFromRay))
            s = sFromRay;
        else
            return false;

        s = Mathf.Max(0.01f, s);
        topPos = origin + up * s;
        return true;
    }

    static bool IsVerticalishPlane(ARPlane plane, Vector3 poseUp)
    {
        Vector3 n = plane != null ? plane.normal : poseUp;
        if (n.sqrMagnitude < 0.01f)
            return false;
        if (plane != null && plane.alignment == PlaneAlignment.Vertical)
            return true;
        return Mathf.Abs(Vector3.Dot(n.normalized, Vector3.up)) < 0.35f;
    }

    static bool ClosestPointOnLines(Vector3 p1, Vector3 d1, Vector3 p2, Vector3 d2, out float t, out float s)
    {
        d1 = d1.normalized;
        d2 = d2.normalized;
        Vector3 r = p1 - p2;
        float a = Vector3.Dot(d1, d1);
        float b = Vector3.Dot(d1, d2);
        float c = Vector3.Dot(d2, d2);
        float d = Vector3.Dot(d1, r);
        float e = Vector3.Dot(d2, r);
        float denom = a * c - b * b;
        if (Mathf.Abs(denom) < 1e-8f)
        {
            t = 0f;
            s = -e;
            return true;
        }

        t = (b * e - c * d) / denom;
        s = (a * e - b * d) / denom;
        return true;
    }

    void PlaceHeightPoint()
    {
        if (currentHeight != null && currentHeight.hasBase && currentHeight.hasTop)
            StartNewHeight();

        if (currentHeight == null)
        {
            currentHeight = new HeightMeasure();
            heights.Add(currentHeight);
        }

        if (!currentHeight.hasBase)
        {
            if (currentHit == null)
                return;

            Vector3 up = currentHitRotation * Vector3.up;
            if (lastHitPlane != null)
            {
                if (lastHitPlane.alignment == PlaneAlignment.Vertical
                    || Mathf.Abs(Vector3.Dot(lastHitPlane.normal, Vector3.up)) < 0.5f)
                    up = Vector3.up;
                else
                    up = lastHitPlane.normal;
            }

            if (Vector3.Dot(up, Vector3.up) < 0f)
                up = -up;
            if (up.sqrMagnitude < 0.01f)
                up = Vector3.up;

            var binding = CreatePointAnchor(currentHit.Value, currentHitRotation, lastHitPlane);
            currentHeight.basePoint = new MeasurePoint { position = currentHit.Value, rotation = currentHitRotation, anchorBinding = binding };
            currentHeight.up = up.normalized;
            currentHeight.hasBase = true;
            RecordPlacementUndoStep();
            lastPlaceTime = Time.unscaledTime;
            AndroidHaptics.LightTap();
            UpdateModeHint();
            return;
        }

        if (!currentHeight.hasTop)
        {
            if (!TrySampleHeight(currentHeight, out var topPos))
                return;
            if (Vector3.Distance(topPos, currentHeight.basePoint.position) < 0.02f)
                return;

            currentHeight.topPoint = new MeasurePoint
            {
                position = topPos,
                rotation = Quaternion.FromToRotation(Vector3.up, currentHeight.up)
            };
            currentHeight.hasTop = true;
            RecordPlacementUndoStep();
            lastPlaceTime = Time.unscaledTime;
            AndroidHaptics.LightTap();
            if (heightGuide != null)
                heightGuide.positionCount = 0;
            UpdateModeHint();
        }
    }

    void StartNewHeight()
    {
        if (currentHeight != null && !currentHeight.hasTop)
        {
            ReleaseHeightAnchors(currentHeight);
            heights.Remove(currentHeight);
        }

        currentHeight = new HeightMeasure();
        heights.Add(currentHeight);
        lastPlaceTime = -10f;
        if (heightGuide != null)
            heightGuide.positionCount = 0;
        UpdateModeHint();
        RefreshHud();
    }

    void UndoHeight()
    {
        if (currentHeight == null || !currentHeight.hasBase)
        {
            for (int i = heights.Count - 1; i >= 0; i--)
            {
                if (heights[i].hasBase)
                {
                    currentHeight = heights[i];
                    break;
                }

                heights.RemoveAt(i);
            }
        }

        if (currentHeight == null || !currentHeight.hasBase)
            return;

        if (currentHeight.hasTop)
        {
            currentHeight.hasTop = false;
            undoSeq = Mathf.Max(0, undoSeq - 1);
        }
        else
        {
            ReleaseHeightAnchors(currentHeight);
            currentHeight.hasBase = false;
            undoSeq = Mathf.Max(0, undoSeq - 1);
            heights.Remove(currentHeight);
            currentHeight = null;
        }

        if (heightGuide != null)
            heightGuide.positionCount = 0;
        UpdateModeHint();
        RefreshHud();
    }

    void DrawHeightVisuals(ref int markerCount, ref int lineCount, ref int badgeCount)
    {
        bool guideUsed = false;
        foreach (var height in heights)
        {
            if (!height.hasBase)
                continue;

            PlaceMarker(GetMarker(markerCount++), height.basePoint, IsDraggedHeightPoint(height, false));

            Vector3 top;
            bool live = mode == MeasureMode.Height && height == currentHeight && height.hasBase && !height.hasTop;
            if (height.hasTop)
                top = height.topPoint.position;
            else if (live && currentHit != null)
                top = currentHit.Value;
            else
                continue;

            if (height.hasTop)
                PlaceMarker(GetMarker(markerCount++), height.topPoint, IsDraggedHeightPoint(height, true));

            var line = GetLine(lineCount++);
            line.positionCount = 2;
            line.SetPosition(0, height.basePoint.position);
            line.SetPosition(1, top);
            ApplyLineWidth(line, height.basePoint.position, top);

            if (live && heightGuide != null)
            {
                heightGuide.positionCount = 2;
                heightGuide.SetPosition(0, height.basePoint.position);
                heightGuide.SetPosition(1, top);
                ApplyLineWidth(heightGuide, height.basePoint.position, top);
                guideUsed = true;
            }

            float meters = Vector3.Distance(height.basePoint.position, top);
            if (meters > DuplicateEpsilon)
                PlaceBadge(GetBadge(badgeCount++), (height.basePoint.position + top) * 0.5f, FormatDistance(meters));
        }

        if (!guideUsed && heightGuide != null)
            heightGuide.positionCount = 0;
    }

    string FormatHeightHud()
    {
        var height = currentHeight;
        if (height == null || !height.hasBase)
        {
            for (int i = heights.Count - 1; i >= 0; i--)
            {
                if (heights[i].hasTop)
                {
                    height = heights[i];
                    break;
                }
            }
        }

        if (height == null || !height.hasBase)
            return null;

        Vector3 top;
        if (height.hasTop)
            top = height.topPoint.position;
        else if (mode == MeasureMode.Height && currentHit != null)
            top = currentHit.Value;
        else
            return null;

        float meters = Vector3.Distance(height.basePoint.position, top);
        if (meters < DuplicateEpsilon)
            return null;
        return "Height  " + FormatDistance(meters);
    }
}
