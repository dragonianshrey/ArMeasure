using System.Collections.Generic;
using UnityEngine;

public partial class MeasureApp
{
    const float AngleSnapToleranceDeg = 4f;
    const float AngleBadgeOffsetMeters = 0.045f;
    static readonly Color AngleTextColor = new Color(1f, 0.88f, 0.35f, 1f);

    bool isAngleSnapped;
    bool wasAngleSnapped;
    float snappedAngleDegrees;

    void ApplyAngleSnap(ref Vector3 aimPos, Quaternion aimRot)
    {
        isAngleSnapped = false;
        snappedAngleDegrees = 0f;

        if (isSnapped || isDraggingPoint)
        {
            wasAngleSnapped = false;
            return;
        }

        Vector3 prev = default;
        Vector3 last = default;
        Vector3 planeNormal = Vector3.up;
        bool hasPriorSegment = false;

        if (mode == MeasureMode.Distance && current != null && current.points.Count >= 2)
        {
            int n = current.points.Count;
            prev = current.points[n - 2].position;
            last = current.points[n - 1].position;
            planeNormal = (aimRot * Vector3.up).normalized;
            if (planeNormal.sqrMagnitude < 0.01f)
                planeNormal = Vector3.up;
            hasPriorSegment = true;
        }
        else if (mode == MeasureMode.Area && currentArea != null && !currentArea.closed && currentArea.points.Count >= 2)
        {
            int n = currentArea.points.Count;
            prev = currentArea.points[n - 2].position;
            last = currentArea.points[n - 1].position;
            planeNormal = currentArea.planeNormal.sqrMagnitude > 0.01f ? currentArea.planeNormal.normalized : Vector3.up;
            hasPriorSegment = true;
        }

        if (!hasPriorSegment)
        {
            wasAngleSnapped = false;
            return;
        }

        if (TrySnapAngleOnPlane(prev, last, aimPos, planeNormal, out var snappedPos, out float snapDeg))
        {
            aimPos = snappedPos;
            isAngleSnapped = true;
            snappedAngleDegrees = snapDeg;
            if (!wasAngleSnapped)
                AndroidHaptics.LightTap();
        }

        wasAngleSnapped = isAngleSnapped;
    }

    static bool TrySnapAngleOnPlane(Vector3 prev, Vector3 last, Vector3 aim, Vector3 normal, out Vector3 snappedPos, out float snapDeg)
    {
        snappedPos = aim;
        snapDeg = 0f;

        Vector3 n = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.up;
        Vector3 prevVec = last - prev;
        prevVec -= n * Vector3.Dot(prevVec, n);
        float prevLen = prevVec.magnitude;
        if (prevLen < 0.02f)
            return false;

        Vector3 candVec = aim - last;
        candVec -= n * Vector3.Dot(candVec, n);
        float candLen = candVec.magnitude;
        if (candLen < 0.02f)
            return false;

        Vector3 prevUnit = prevVec / prevLen;
        Vector3 candUnit = candVec / candLen;
        float deg = Vector3.Angle(-prevUnit, candUnit);

        if (Mathf.Abs(deg - 90f) <= AngleSnapToleranceDeg)
        {
            Vector3 perp = Vector3.Cross(n, prevUnit).normalized;
            if (Vector3.Dot(candVec, perp) < 0f)
                perp = -perp;
            float projLen = Mathf.Max(0.02f, Vector3.Dot(candVec, perp));
            snappedPos = last + perp * projLen;
            snapDeg = 90f;
            return true;
        }

        if (Mathf.Abs(deg - 180f) <= AngleSnapToleranceDeg)
        {
            float projLen = Mathf.Max(0.02f, Vector3.Dot(candVec, prevUnit));
            snappedPos = last + prevUnit * projLen;
            snapDeg = 180f;
            return true;
        }

        return false;
    }

    void DrawVertexAngleBadge(Vector3 prev, Vector3 vertex, Vector3 next, Vector3 planeNormal, ref int badgeCount)
    {
        Vector3 n = planeNormal.sqrMagnitude > 0.01f ? planeNormal.normalized : Vector3.up;
        Vector3 u = prev - vertex;
        Vector3 v = next - vertex;
        u -= n * Vector3.Dot(u, n);
        v -= n * Vector3.Dot(v, n);
        if (u.sqrMagnitude < 0.0004f || v.sqrMagnitude < 0.0004f)
            return;

        u.Normalize();
        v.Normalize();
        float deg = Vector3.Angle(u, v);
        Vector3 bisector = u + v;
        if (bisector.sqrMagnitude < 0.01f)
            bisector = Vector3.Cross(n, u);
        bisector.Normalize();

        Vector3 badgePos = vertex + bisector * AngleBadgeOffsetMeters;
        PlaceBadge(GetBadge(badgeCount++), badgePos, $"{deg:0.0}°", true);
    }

    void DrawLiveSnapAngleBadge(Vector3 prev, Vector3 vertex, Vector3 aim, Vector3 planeNormal, ref int badgeCount)
    {
        if (!isAngleSnapped)
            return;

        Vector3 n = planeNormal.sqrMagnitude > 0.01f ? planeNormal.normalized : Vector3.up;
        Vector3 u = (prev - vertex);
        Vector3 v = (aim - vertex);
        u -= n * Vector3.Dot(u, n);
        v -= n * Vector3.Dot(v, n);
        if (u.sqrMagnitude < 0.0004f || v.sqrMagnitude < 0.0004f)
            return;

        Vector3 bisector = u.normalized + v.normalized;
        if (bisector.sqrMagnitude < 0.01f)
            bisector = Vector3.Cross(n, u.normalized);
        bisector.Normalize();

        PlaceBadge(GetBadge(badgeCount++), vertex + bisector * AngleBadgeOffsetMeters, $"{snappedAngleDegrees:0}°", true);
    }
}
