using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public partial class MeasureApp
{
    const float VolumeMinEdgeMeters = 0.02f;

    class VolumeBox
    {
        public int step; // 1=A, 2=B(Length), 3=Width, 4=Height(complete)
        public MeasurePoint cornerA;
        public MeasurePoint cornerB;
        public Vector3 planeNormal = Vector3.up;
        public Vector3 lengthDir = Vector3.right;
        public Vector3 widthDir = Vector3.forward;
        public float length;
        public float width;
        public float height;
    }

    readonly List<VolumeBox> volumes = new List<VolumeBox>();
    VolumeBox currentVolume;
    Button volumeModeButton;

    void EnsureVolumeModeButton()
    {
        if (volumeModeButton != null)
            return;
        if (distanceModeButton == null || areaModeButton == null || heightModeButton == null)
            return;

        // Re-anchor the 3 existing tabs to 4 equal slots (0..0.25, 0.25..0.5, 0.5..0.75, 0.75..1.0)
        SetModeTabSlot(distanceModeButton, 0.00f, 0.25f);
        SetModeTabSlot(areaModeButton, 0.25f, 0.50f);
        SetModeTabSlot(heightModeButton, 0.50f, 0.75f);

        var parent = heightModeButton.transform.parent;
        var clone = Instantiate(heightModeButton.gameObject, parent);
        clone.name = "VolumeModeButton";
        volumeModeButton = clone.GetComponent<Button>();
        volumeModeButton.onClick.RemoveAllListeners();
        volumeModeButton.onClick.AddListener(() => SetMode(MeasureMode.Volume));
        SetModeTabSlot(volumeModeButton, 0.75f, 1.00f);

        var label = clone.GetComponentInChildren<Text>(true);
        if (label != null)
            label.text = "Volume";
    }

    static void SetModeTabSlot(Button button, float minX, float maxX)
    {
        if (button == null)
            return;
        var rt = button.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = new Vector2(minX, 0f);
            rt.anchorMax = new Vector2(maxX, 1f);
            rt.anchoredPosition = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(-10f, -18f);
        }

        var label = button.GetComponentInChildren<Text>(true);
        if (label != null)
        {
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 18;
            label.resizeTextMaxSize = 30;
        }
    }

    void AppendVolumeSnapPoints(List<MeasurePoint> dest)
    {
        foreach (var box in volumes)
        {
            if (box.step >= 1)
                dest.Add(box.cornerA);
            if (box.step >= 2)
                dest.Add(box.cornerB);
        }
    }

    void UpdateVolumeCursor()
    {
        if (isDraggingPoint)
            return;

        if (currentVolume == null || currentVolume.step != 3)
            return;

        if (!TrySampleVolumeHeight(currentVolume, out float h, out Vector3 topPos))
            return;

        var up = currentVolume.planeNormal;
        var topRot = Quaternion.FromToRotation(Vector3.up, up);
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
            reticle.position += up * 0.003f;
            reticleVisibility = Mathf.MoveTowards(reticleVisibility, 1f, ReticleFadeSpeed * Time.deltaTime);
            SetReticleVisibility(reticleVisibility);
        }
    }

    bool TrySampleVolumeHeight(VolumeBox box, out float h, out Vector3 topPos)
    {
        Vector3 up = box.planeNormal.sqrMagnitude > 0.01f ? box.planeNormal.normalized : Vector3.up;
        Vector3 axisOrigin = box.cornerA.position + box.lengthDir * (box.length * 0.5f) + box.widthDir * (box.width * 0.5f);

        float s = float.NaN;
        if (arCamera != null)
        {
            var ray = arCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (ClosestPointOnLines(ray.origin, ray.direction, axisOrigin, up, out _, out float sRay))
                s = sRay;
        }

        if (float.IsNaN(s) && hits.Count > 0)
            s = Vector3.Dot(hits[0].pose.position - axisOrigin, up);

        if (float.IsNaN(s))
        {
            h = 0f;
            topPos = axisOrigin;
            return false;
        }

        h = Mathf.Max(VolumeMinEdgeMeters, s);
        topPos = axisOrigin + up * h;
        return true;
    }

    void PlaceVolumePoint()
    {
        if (currentVolume != null && currentVolume.step >= 4)
            StartNewVolume();

        if (currentVolume == null)
        {
            currentVolume = new VolumeBox();
            volumes.Add(currentVolume);
        }

        if (currentVolume.step == 0)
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
            currentVolume.cornerA = new MeasurePoint { position = currentHit.Value, rotation = currentHitRotation, anchorBinding = binding };
            currentVolume.planeNormal = up.normalized;
            currentVolume.step = 1;
            RecordPlacementUndoStep();
            lastPlaceTime = Time.unscaledTime;
            AndroidHaptics.LightTap();
            UpdateModeHint();
            return;
        }

        if (currentVolume.step == 1)
        {
            if (currentHit == null)
                return;

            Vector3 proj = ProjectOnPlane(currentHit.Value, currentVolume.cornerA.position, currentVolume.planeNormal);
            Vector3 edge = proj - currentVolume.cornerA.position;
            float len = edge.magnitude;
            if (len < VolumeMinEdgeMeters)
                return;

            currentVolume.cornerB = new MeasurePoint { position = proj, rotation = currentHitRotation };
            currentVolume.lengthDir = edge / len;
            currentVolume.length = len;
            currentVolume.widthDir = Vector3.Cross(currentVolume.planeNormal, currentVolume.lengthDir).normalized;
            currentVolume.step = 2;
            RecordPlacementUndoStep();
            lastPlaceTime = Time.unscaledTime;
            AndroidHaptics.LightTap();
            UpdateModeHint();
            return;
        }

        if (currentVolume.step == 2)
        {
            if (currentHit == null)
                return;

            Vector3 proj = ProjectOnPlane(currentHit.Value, currentVolume.cornerA.position, currentVolume.planeNormal);
            float w = Vector3.Dot(proj - currentVolume.cornerA.position, currentVolume.widthDir);
            if (Mathf.Abs(w) < VolumeMinEdgeMeters)
                return;

            if (w < 0f)
            {
                currentVolume.widthDir = -currentVolume.widthDir;
                w = -w;
            }

            currentVolume.width = w;
            currentVolume.step = 3;
            RecordPlacementUndoStep();
            lastPlaceTime = Time.unscaledTime;
            AndroidHaptics.LightTap();
            UpdateModeHint();
            return;
        }

        if (currentVolume.step == 3)
        {
            if (!TrySampleVolumeHeight(currentVolume, out float h, out _))
                return;
            if (h < VolumeMinEdgeMeters)
                return;

            currentVolume.height = h;
            currentVolume.step = 4;
            RecordPlacementUndoStep();
            lastPlaceTime = Time.unscaledTime;
            AndroidHaptics.LightTap();
            UpdateModeHint();
        }
    }

    void StartNewVolume()
    {
        if (currentVolume != null && currentVolume.step < 4)
        {
            ReleaseVolumeAnchors(currentVolume);
            volumes.Remove(currentVolume);
        }

        currentVolume = new VolumeBox();
        volumes.Add(currentVolume);
        lastPlaceTime = -10f;
        UpdateModeHint();
        RefreshHud();
    }

    void UndoVolume()
    {
        if (currentVolume == null || currentVolume.step == 0)
        {
            for (int i = volumes.Count - 1; i >= 0; i--)
            {
                if (volumes[i].step > 0)
                {
                    currentVolume = volumes[i];
                    break;
                }
                volumes.RemoveAt(i);
            }
        }

        if (currentVolume == null || currentVolume.step == 0)
            return;

        if (currentVolume.step == 4)
        {
            currentVolume.height = 0f;
            currentVolume.step = 3;
        }
        else if (currentVolume.step == 3)
        {
            currentVolume.width = 0f;
            currentVolume.step = 2;
        }
        else if (currentVolume.step == 2)
        {
            currentVolume.length = 0f;
            currentVolume.step = 1;
        }
        else
        {
            ReleaseVolumeAnchors(currentVolume);
            currentVolume.step = 0;
            volumes.Remove(currentVolume);
            currentVolume = null;
        }

        undoSeq = Mathf.Max(0, undoSeq - 1);
        UpdateModeHint();
        RefreshHud();
    }

    void ReleaseVolumeAnchors(VolumeBox box)
    {
        if (box == null)
            return;
        ReleasePointAnchor(ref box.cornerA);
        ReleasePointAnchor(ref box.cornerB);
    }

    void SyncVolumeAnchors()
    {
        for (int i = 0; i < volumes.Count; i++)
        {
            var box = volumes[i];
            if (box.step < 1)
                continue;
            Vector3 oldA = box.cornerA.position;
            if (SyncSinglePoint(ref box.cornerA))
            {
                Vector3 delta = box.cornerA.position - oldA;
                box.cornerB.position += delta;
            }
        }
    }

    void DrawVolumeVisuals(ref int markerCount, ref int lineCount, ref int badgeCount, ref int fillCount)
    {
        foreach (var box in volumes)
        {
            if (box.step < 1)
                continue;

            PlaceMarker(GetMarker(markerCount++), box.cornerA);

            bool isLive = !isDraggingPoint && mode == MeasureMode.Volume && box == currentVolume;
            Vector3 n = box.planeNormal.sqrMagnitude > 0.01f ? box.planeNormal.normalized : Vector3.up;

            // Step 1 live preview: A -> aim (Length)
            if (box.step == 1)
            {
                if (isLive && currentHit != null)
                {
                    Vector3 b = ProjectOnPlane(currentHit.Value, box.cornerA.position, n);
                    float len = Vector3.Distance(box.cornerA.position, b);
                    if (len > DuplicateEpsilon)
                    {
                        var line = GetLine(lineCount++);
                        line.positionCount = 2;
                        line.SetPosition(0, box.cornerA.position);
                        line.SetPosition(1, b);
                        ApplyLineWidth(line, box.cornerA.position, b);
                        PlaceBadge(GetBadge(badgeCount++), (box.cornerA.position + b) * 0.5f, "L " + FormatDistance(len));
                    }
                }
                continue;
            }

            PlaceMarker(GetMarker(markerCount++), box.cornerB);

            Vector3 p0 = box.cornerA.position;
            Vector3 p1 = p0 + box.lengthDir * box.length;
            Vector3 wDir = box.widthDir;
            float w = box.width;

            if (box.step == 2)
            {
                if (isLive && currentHit != null)
                {
                    Vector3 proj = ProjectOnPlane(currentHit.Value, p0, n);
                    float signedW = Vector3.Dot(proj - p0, wDir);
                    if (signedW < 0f)
                    {
                        wDir = -wDir;
                        signedW = -signedW;
                    }
                    w = signedW;
                }

                if (w < DuplicateEpsilon)
                {
                    var edgeLine = GetLine(lineCount++);
                    edgeLine.positionCount = 2;
                    edgeLine.SetPosition(0, p0);
                    edgeLine.SetPosition(1, p1);
                    ApplyLineWidth(edgeLine, p0, p1);
                    PlaceBadge(GetBadge(badgeCount++), (p0 + p1) * 0.5f, "L " + FormatDistance(box.length));
                    continue;
                }
            }

            Vector3 p2 = p1 + wDir * w;
            Vector3 p3 = p0 + wDir * w;
            if (box.step >= 3)
            {
                PlaceMarker(GetMarker(markerCount++), new MeasurePoint { position = p2, rotation = box.cornerA.rotation });
                PlaceMarker(GetMarker(markerCount++), new MeasurePoint { position = p3, rotation = box.cornerA.rotation });
            }

            // Base rectangle wireframe
            var baseLoop = GetLine(lineCount++);
            baseLoop.positionCount = 5;
            baseLoop.SetPosition(0, p0);
            baseLoop.SetPosition(1, p1);
            baseLoop.SetPosition(2, p2);
            baseLoop.SetPosition(3, p3);
            baseLoop.SetPosition(4, p0);
            ApplyLineWidth(baseLoop, p0, p2);

            PlaceBadge(GetBadge(badgeCount++), (p0 + p1) * 0.5f, "L " + FormatDistance(box.length));
            PlaceBadge(GetBadge(badgeCount++), (p1 + p2) * 0.5f, "W " + FormatDistance(w));

            float h = box.height;
            if (box.step == 3 && isLive && TrySampleVolumeHeight(box, out float liveH, out _))
                h = liveH;

            if (h > DuplicateEpsilon)
            {
                Vector3 upOff = n * h;
                Vector3 t0 = p0 + upOff;
                Vector3 t1 = p1 + upOff;
                Vector3 t2 = p2 + upOff;
                Vector3 t3 = p3 + upOff;

                // Top rectangle loop
                var topLoop = GetLine(lineCount++);
                topLoop.positionCount = 5;
                topLoop.SetPosition(0, t0);
                topLoop.SetPosition(1, t1);
                topLoop.SetPosition(2, t2);
                topLoop.SetPosition(3, t3);
                topLoop.SetPosition(4, t0);
                ApplyLineWidth(topLoop, t0, t2);

                // 4 vertical edges
                DrawBoxEdge(GetLine(lineCount++), p0, t0);
                DrawBoxEdge(GetLine(lineCount++), p1, t1);
                DrawBoxEdge(GetLine(lineCount++), p2, t2);
                DrawBoxEdge(GetLine(lineCount++), p3, t3);

                // Translucent 3D box mesh (reuses bundled URP AreaFill shader/material)
                BuildBoxMesh(GetFill(fillCount++), p0, p1, p2, p3, t0, t1, t2, t3);

                PlaceBadge(GetBadge(badgeCount++), (p1 + t1) * 0.5f, "H " + FormatDistance(h));
            }
            else
            {
                // Base rectangle translucent fill during step 2 preview
                BuildQuadFillMesh(GetFill(fillCount++), p0, p1, p2, p3, n);
            }
        }
    }

    void DrawBoxEdge(LineRenderer line, Vector3 a, Vector3 b)
    {
        line.positionCount = 2;
        line.SetPosition(0, a);
        line.SetPosition(1, b);
        ApplyLineWidth(line, a, b);
    }

    static void BuildQuadFillMesh(MeshFilter filter, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal)
    {
        var mesh = filter.sharedMesh;
        if (mesh == null)
        {
            mesh = new Mesh { name = "VolumeBaseFill" };
            filter.sharedMesh = mesh;
        }

        Vector3 lift = normal * 0.002f;
        mesh.Clear();
        mesh.vertices = new[] { p0 + lift, p1 + lift, p2 + lift, p3 + lift };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    static void BuildBoxMesh(MeshFilter filter,
        Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
        Vector3 t0, Vector3 t1, Vector3 t2, Vector3 t3)
    {
        var mesh = filter.sharedMesh;
        if (mesh == null)
        {
            mesh = new Mesh { name = "VolumeBoxFill" };
            filter.sharedMesh = mesh;
        }

        mesh.Clear();
        mesh.vertices = new[] { p0, p1, p2, p3, t0, t1, t2, t3 };
        mesh.triangles = new[]
        {
            // Bottom
            0, 1, 2, 0, 2, 3,
            // Top
            4, 6, 5, 4, 7, 6,
            // Front (p0-p1-t1-t0)
            0, 4, 5, 0, 5, 1,
            // Right (p1-p2-t2-t1)
            1, 5, 6, 1, 6, 2,
            // Back (p2-p3-t3-t2)
            2, 6, 7, 2, 7, 3,
            // Left (p3-p0-t0-t3)
            3, 7, 4, 3, 4, 0
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    string FormatVolumeHud()
    {
        var box = currentVolume;
        if ((box == null || box.step < 2) && volumes.Count > 0)
        {
            for (int i = volumes.Count - 1; i >= 0; i--)
            {
                if (volumes[i].step >= 4)
                {
                    box = volumes[i];
                    break;
                }
            }
        }

        if (box == null || box.step < 2)
            return null;

        if (box.step == 2)
            return "Length  " + FormatDistance(box.length);

        float h = box.height;
        if (box.step == 3 && TrySampleVolumeHeight(box, out float liveH, out _))
            h = liveH;

        if (h <= DuplicateEpsilon)
            return $"Base  {FormatDistance(box.length)} × {FormatDistance(box.width)}";

        return "Volume  " + FormatVolume(box.length * box.width * h);
    }

    string FormatVolume(float cubicMeters)
    {
        return FormatVolumeForSystem(cubicMeters, units);
    }

    static string FormatVolumeForSystem(float cubicMeters, UnitSystem system)
    {
        if (system == UnitSystem.Metric)
        {
            if (cubicMeters < 0.001f)
                return $"{cubicMeters * 1000000f:0} cm³";
            if (cubicMeters < 0.1f)
                return $"{cubicMeters * 1000f:0.0} L";
            return $"{cubicMeters:0.00} m³";
        }

        const float cubicMetersToCubicFeet = 35.3146667f;
        float cuFt = cubicMeters * cubicMetersToCubicFeet;
        if (cuFt < 0.1f)
            return $"{cuFt * 1728f:0} in³";
        return $"{cuFt:0.00} ft³";
    }
}
