using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public partial class MeasureApp
{
    void AppendAreaSnapPoints(List<MeasurePoint> dest)
    {
        foreach (var area in areas)
            dest.AddRange(area.points);
    }

    void PlaceAreaPoint()
    {
        if (currentHit == null)
            return;

        if (currentArea != null && currentArea.closed)
            StartNewArea();

        if (currentArea == null)
        {
            currentArea = new AreaShape();
            areas.Add(currentArea);
        }

        if (snappedToAreaStart && currentArea.points.Count >= 3)
        {
            CloseArea(currentArea);
            RecordPlacementUndoStep();
            AndroidHaptics.LightTap();
            UpdateModeHint();
            return;
        }

        var pos = currentHit.Value;
        if (currentArea.points.Count > 0 && NearlySame(currentArea.points[currentArea.points.Count - 1].position, pos))
            return;

        if (currentArea.points.Count == 0)
        {
            currentArea.planeOrigin = pos;
            currentArea.planeNormal = (currentHitRotation * Vector3.up).normalized;
            if (currentArea.planeNormal.sqrMagnitude < 0.01f)
                currentArea.planeNormal = Vector3.up;
        }

        var projected = ProjectOnPlane(pos, currentArea.planeOrigin, currentArea.planeNormal);
        var binding = CreatePointAnchor(projected, currentHitRotation, lastHitPlane);
        currentArea.points.Add(new MeasurePoint { position = projected, rotation = currentHitRotation, anchorBinding = binding });
        RecordPlacementUndoStep();
        lastPlaceTime = Time.unscaledTime;
        AndroidHaptics.LightTap();
        UpdateModeHint();
    }

    void CloseArea(AreaShape area)
    {
        if (area == null || area.points.Count < 3)
            return;
        RecalculateAreaPlane(area);
        for (int i = 0; i < area.points.Count; i++)
        {
            var p = area.points[i];
            p.position = ProjectOnPlane(p.position, area.planeOrigin, area.planeNormal);
            area.points[i] = p;
        }

        area.closed = true;
        currentArea = new AreaShape();
        areas.Add(currentArea);
    }

    void StartNewArea()
    {
        if (currentArea != null && !currentArea.closed && currentArea.points.Count < 3)
        {
            ReleaseAreaAnchors(currentArea);
            areas.Remove(currentArea);
        }

        currentArea = new AreaShape();
        areas.Add(currentArea);
        lastPlaceTime = -10f;
        UpdateModeHint();
        RefreshHud();
    }

    void UndoArea()
    {
        if (currentArea == null || currentArea.points.Count == 0)
        {
            for (int i = areas.Count - 1; i >= 0; i--)
            {
                if (areas[i].points.Count > 0)
                {
                    currentArea = areas[i];
                    if (currentArea.closed)
                    {
                        currentArea.closed = false;
                        undoSeq = Mathf.Max(0, undoSeq - 1);
                        UpdateModeHint();
                        RefreshHud();
                        return;
                    }

                    break;
                }

                areas.RemoveAt(i);
            }
        }

        if (currentArea == null || currentArea.points.Count == 0)
            return;

        int lastIdx = currentArea.points.Count - 1;
        var removed = currentArea.points[lastIdx];
        ReleasePointAnchor(ref removed);
        currentArea.points.RemoveAt(lastIdx);
        undoSeq = Mathf.Max(0, undoSeq - 1);
        if (currentArea.points.Count == 0)
        {
            areas.Remove(currentArea);
            currentArea = null;
        }

        UpdateModeHint();
        RefreshHud();
    }

    void DrawAreaVisuals(ref int markerCount, ref int lineCount, ref int badgeCount, ref int fillCount)
    {
        bool previewUsed = false;
        foreach (var area in areas)
        {
            for (int i = 0; i < area.points.Count; i++)
                PlaceMarker(GetMarker(markerCount++), area.points[i], IsDraggedAreaPoint(area, i));

            if (area.points.Count == 0)
                continue;

            var live = new List<Vector3>(area.points.Count + 1);
            for (int i = 0; i < area.points.Count; i++)
                live.Add(area.points[i].position);

            bool closingPreview = !isDraggingPoint && !area.closed && area == currentArea && snappedToAreaStart && area.points.Count >= 3;
            bool nextEdge = !isDraggingPoint && !area.closed && area == currentArea && currentHit != null && !closingPreview && mode == MeasureMode.Area;
            if (nextEdge)
            {
                var aim = ProjectOnPlane(currentHit.Value, area.planeOrigin, area.planeNormal);
                if (!NearlySame(live[live.Count - 1], aim))
                    live.Add(aim);
            }

            if (live.Count >= 2)
            {
                var line = GetLine(lineCount++);
                if (area.closed || closingPreview)
                {
                    line.positionCount = live.Count + 1;
                    for (int i = 0; i < live.Count; i++)
                        line.SetPosition(i, live[i]);
                    line.SetPosition(live.Count, live[0]);
                }
                else
                {
                    line.positionCount = live.Count;
                    for (int i = 0; i < live.Count; i++)
                        line.SetPosition(i, live[i]);
                }

                ApplyLineWidth(line, live[0], live[live.Count - 1]);
            }

            int committedEdges = area.closed ? area.points.Count : area.points.Count - 1;
            for (int i = 0; i < committedEdges; i++)
            {
                var a = area.points[i].position;
                var b = area.points[(i + 1) % area.points.Count].position;
                PlaceBadge(GetBadge(badgeCount++), (a + b) * 0.5f, FormatDistance(Vector3.Distance(a, b)));
            }

            if (area.points.Count >= 3)
            {
                int nPts = area.points.Count;
                int startIdx = area.closed ? 0 : 1;
                int endIdx = area.closed ? nPts : nPts - 1;
                for (int i = startIdx; i < endIdx; i++)
                {
                    var prev = area.points[(i - 1 + nPts) % nPts].position;
                    var curr = area.points[i].position;
                    var next = area.points[(i + 1) % nPts].position;
                    DrawVertexAngleBadge(prev, curr, next, area.planeNormal, ref badgeCount);
                }
            }

            if (nextEdge && live.Count > area.points.Count)
            {
                var a = area.points[area.points.Count - 1].position;
                var b = live[live.Count - 1];
                PlaceBadge(GetBadge(badgeCount++), (a + b) * 0.5f, FormatDistance(Vector3.Distance(a, b)));
                if (isAngleSnapped && area.points.Count >= 2)
                    DrawLiveSnapAngleBadge(area.points[area.points.Count - 2].position, a, b, area.planeNormal, ref badgeCount);
                if (previewLine != null && mode == MeasureMode.Area)
                {
                    previewLine.positionCount = 2;
                    previewLine.SetPosition(0, a);
                    previewLine.SetPosition(1, b);
                    ApplyLineWidth(previewLine, a, b);
                    previewUsed = true;
                }
            }

            if (closingPreview && previewLine != null && mode == MeasureMode.Area)
            {
                var a = area.points[area.points.Count - 1].position;
                var b = area.points[0].position;
                previewLine.positionCount = 2;
                previewLine.SetPosition(0, a);
                previewLine.SetPosition(1, b);
                ApplyLineWidth(previewLine, a, b);
                PlaceBadge(GetBadge(badgeCount++), (a + b) * 0.5f, FormatDistance(Vector3.Distance(a, b)));
                previewUsed = true;
            }

            bool showFill = area.closed || (area == currentArea && (closingPreview || area.points.Count >= 3));
            if (showFill)
            {
                var fillPts = new List<Vector3>(area.points.Count);
                for (int i = 0; i < area.points.Count; i++)
                    fillPts.Add(area.points[i].position);
                var fill = GetFill(fillCount++);
                BuildAreaMesh(fill, fillPts, area.planeNormal);
                var centroid = PolygonCentroid(fillPts, area.planeNormal);
                PlaceBadge(GetBadge(badgeCount++), centroid, FormatArea(PolygonArea(fillPts, area.planeNormal)));
            }
        }

        if (!previewUsed && previewLine != null && mode == MeasureMode.Area)
            previewLine.positionCount = 0;
    }

    string FormatAreaHud()
    {
        var area = currentArea;
        if ((area == null || area.points.Count < 3) && areas.Count > 0)
        {
            for (int i = areas.Count - 1; i >= 0; i--)
            {
                if (areas[i].closed && areas[i].points.Count >= 3)
                {
                    area = areas[i];
                    break;
                }
            }
        }

        if (area == null || area.points.Count < 3)
            return null;

        var pts = new List<Vector3>(area.points.Count);
        for (int i = 0; i < area.points.Count; i++)
            pts.Add(area.points[i].position);
        return "Area  " + FormatArea(PolygonArea(pts, area.planeNormal));
    }

    MeshFilter GetFill(int index)
    {
        while (fillPool.Count <= index)
        {
            var go = new GameObject("AreaFill_" + fillPool.Count);
            go.transform.SetParent(fillRoot, false);
            var filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            var mat = areaFillMaterial != null ? areaFillMaterial : FindMaterial("AreaFill");
            if (mat != null)
                renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            filter.sharedMesh = new Mesh { name = go.name };
            fillPool.Add(filter);
        }

        var fill = fillPool[index];
        fill.gameObject.SetActive(true);
        return fill;
    }

    static void RecalculateAreaPlane(AreaShape area)
    {
        if (area.points.Count < 3)
            return;

        Vector3 n = Vector3.zero;
        Vector3 c = Vector3.zero;
        for (int i = 0; i < area.points.Count; i++)
        {
            var a = area.points[i].position;
            var b = area.points[(i + 1) % area.points.Count].position;
            n.x += (a.y - b.y) * (a.z + b.z);
            n.y += (a.z - b.z) * (a.x + b.x);
            n.z += (a.x - b.x) * (a.y + b.y);
            c += a;
        }

        if (n.sqrMagnitude > 0.0001f)
            area.planeNormal = n.normalized;
        area.planeOrigin = c / area.points.Count;
        if (Vector3.Dot(area.planeNormal, Vector3.up) < 0f)
            area.planeNormal = -area.planeNormal;
    }

    static Vector3 ProjectOnPlane(Vector3 point, Vector3 origin, Vector3 normal)
    {
        var n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        return point - n * Vector3.Dot(point - origin, n);
    }

    static float PolygonArea(List<Vector3> pts, Vector3 normal)
    {
        if (pts == null || pts.Count < 3)
            return 0f;

        Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        Vector3 origin = pts[0];
        Vector3 axisX = Vector3.Cross(n, Mathf.Abs(Vector3.Dot(n, Vector3.up)) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 axisY = Vector3.Cross(n, axisX);
        float sum = 0f;
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i] - origin;
            var b = pts[(i + 1) % pts.Count] - origin;
            float ax = Vector3.Dot(a, axisX);
            float ay = Vector3.Dot(a, axisY);
            float bx = Vector3.Dot(b, axisX);
            float by = Vector3.Dot(b, axisY);
            sum += ax * by - bx * ay;
        }

        return Mathf.Abs(sum) * 0.5f;
    }

    static Vector3 PolygonCentroid(List<Vector3> pts, Vector3 normal)
    {
        if (pts == null || pts.Count == 0)
            return Vector3.zero;
        if (pts.Count < 3)
        {
            Vector3 s = Vector3.zero;
            foreach (var p in pts) s += p;
            return s / pts.Count;
        }

        Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        Vector3 origin = pts[0];
        Vector3 axisX = Vector3.Cross(n, Mathf.Abs(Vector3.Dot(n, Vector3.up)) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 axisY = Vector3.Cross(n, axisX);
        float sum = 0f;
        float cx = 0f;
        float cy = 0f;
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i] - origin;
            var b = pts[(i + 1) % pts.Count] - origin;
            float ax = Vector3.Dot(a, axisX);
            float ay = Vector3.Dot(a, axisY);
            float bx = Vector3.Dot(b, axisX);
            float by = Vector3.Dot(b, axisY);
            float cross = ax * by - bx * ay;
            sum += cross;
            cx += (ax + bx) * cross;
            cy += (ay + by) * cross;
        }

        if (Mathf.Abs(sum) < 1e-8f)
        {
            Vector3 s = Vector3.zero;
            foreach (var p in pts) s += p;
            return s / pts.Count;
        }

        cx /= (3f * sum);
        cy /= (3f * sum);
        return origin + axisX * cx + axisY * cy;
    }

    static void BuildAreaMesh(MeshFilter filter, List<Vector3> pts, Vector3 normal)
    {
        var mesh = filter.sharedMesh;
        if (mesh == null)
        {
            mesh = new Mesh { name = filter.name };
            filter.sharedMesh = mesh;
        }

        mesh.Clear();
        if (pts == null || pts.Count < 3)
            return;

        var n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        var localOrigin = pts[0];
        filter.transform.position = localOrigin;
        filter.transform.rotation = Quaternion.LookRotation(
            Mathf.Abs(Vector3.Dot(n, Vector3.forward)) > 0.95f ? Vector3.right : Vector3.forward, n);

        var verts = new Vector3[pts.Count];
        var norms = new Vector3[pts.Count];
        for (int i = 0; i < pts.Count; i++)
        {
            verts[i] = filter.transform.InverseTransformPoint(pts[i]);
            norms[i] = Vector3.up;
        }

        var tris = Triangulate(verts);
        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
    }

    static int[] Triangulate(Vector3[] verts)
    {
        int n = verts.Length;
        if (n == 3)
            return new[] { 0, 1, 2 };

        var idx = new List<int>(n);
        for (int i = 0; i < n; i++)
            idx.Add(i);

        var tris = new List<int>((n - 2) * 3);
        int guard = 0;
        while (idx.Count > 3 && guard++ < n * n)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int i0 = idx[(i + idx.Count - 1) % idx.Count];
                int i1 = idx[i];
                int i2 = idx[(i + 1) % idx.Count];
                var a = verts[i0];
                var b = verts[i1];
                var c = verts[i2];
                if (!IsConvex(a, b, c))
                    continue;
                bool hasPoint = false;
                for (int j = 0; j < idx.Count; j++)
                {
                    int k = idx[j];
                    if (k == i0 || k == i1 || k == i2)
                        continue;
                    if (PointInTriangle(verts[k], a, b, c))
                    {
                        hasPoint = true;
                        break;
                    }
                }

                if (hasPoint)
                    continue;

                tris.Add(i0);
                tris.Add(i1);
                tris.Add(i2);
                idx.RemoveAt(i);
                clipped = true;
                break;
            }

            if (!clipped)
                break;
        }

        if (idx.Count >= 3)
        {
            tris.Add(idx[0]);
            tris.Add(idx[1]);
            tris.Add(idx[2]);
        }

        if (tris.Count < 3)
        {
            tris.Clear();
            for (int i = 1; i < n - 1; i++)
            {
                tris.Add(0);
                tris.Add(i);
                tris.Add(i + 1);
            }
        }

        return tris.ToArray();
    }

    static bool IsConvex(Vector3 a, Vector3 b, Vector3 c)
    {
        var cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        return cross > 0.0000001f;
    }

    static bool PointInTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        bool b1 = Sign(p, a, b) < 0f;
        bool b2 = Sign(p, b, c) < 0f;
        bool b3 = Sign(p, c, a) < 0f;
        return b1 == b2 && b2 == b3;
    }

    static float Sign(Vector3 p1, Vector3 p2, Vector3 p3)
    {
        return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
    }
}
