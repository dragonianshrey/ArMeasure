using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public partial class MeasureApp
{
    const float DepthMinDistanceMeters = 0.15f;
    const float DepthMaxDistanceMeters = 6.0f;
    const float AnchorSyncEpsilonSq = 1e-8f;

    class AnchorBinding
    {
        public ARAnchor anchor;
        public bool released;
    }

    bool lastHitWasDepth;
    bool appDestroying;

    void ConfigureOcclusionManager()
    {
        if (occlusionManager == null)
            occlusionManager = FindFirstObjectByType<AROcclusionManager>();
        if (occlusionManager == null)
            return;

        // Generate environment depth for raycasting fallback without visually occluding measurement overlays.
        occlusionManager.requestedHumanStencilMode = HumanSegmentationStencilMode.Disabled;
        occlusionManager.requestedHumanDepthMode = HumanSegmentationDepthMode.Disabled;
        occlusionManager.requestedEnvironmentDepthMode = EnvironmentDepthMode.Best;
        occlusionManager.environmentDepthTemporalSmoothingRequested = true;
        occlusionManager.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.NoOcclusion;
    }

    bool IsDepthAvailable()
    {
        if (occlusionManager == null || !occlusionManager.enabled)
            return false;

        var desc = occlusionManager.descriptor;
        if (desc == null || desc.environmentDepthImageSupported != Supported.Supported)
            return false;

        return occlusionManager.currentEnvironmentDepthMode != EnvironmentDepthMode.Disabled;
    }

    bool TryRaycastSurface(Vector2 screenPos, List<ARRaycastHit> buffer, out Pose pose, out ARPlane hitPlane, out bool fromDepth)
    {
        pose = default;
        hitPlane = null;
        fromDepth = false;

        if (raycastManager == null)
            return false;

        if (raycastManager.Raycast(screenPos, buffer, TrackableType.PlaneWithinPolygon) && buffer.Count > 0)
        {
            pose = buffer[0].pose;
            hitPlane = buffer[0].trackable as ARPlane;
            fromDepth = false;
            return true;
        }

        if (IsDepthAvailable() && raycastManager.Raycast(screenPos, buffer, TrackableType.Depth) && buffer.Count > 0)
        {
            var candidate = buffer[0].pose;
            if (arCamera != null)
            {
                float dist = Vector3.Distance(arCamera.transform.position, candidate.position);
                if (dist < DepthMinDistanceMeters || dist > DepthMaxDistanceMeters)
                {
                    buffer.Clear();
                    return false;
                }
            }

            pose = candidate;
            hitPlane = null;
            fromDepth = true;
            return true;
        }

        buffer.Clear();
        return false;
    }

    AnchorBinding CreatePointAnchor(Vector3 position, Quaternion rotation, ARPlane plane)
    {
        if (anchorManager == null || !anchorManager.enabled || anchorManager.subsystem == null)
            return null;

        var binding = new AnchorBinding();
        var pose = new Pose(position, rotation);

        if (plane != null && plane.trackingState != TrackingState.None)
        {
            try
            {
                binding.anchor = anchorManager.AttachAnchor(plane, pose);
                if (binding.anchor != null)
                    return binding;
            }
            catch (Exception)
            {
                // Fall back to a world anchor if plane attachment is rejected.
            }
        }

        AddWorldAnchorAsync(binding, pose);
        return binding;
    }

    async void AddWorldAnchorAsync(AnchorBinding binding, Pose pose)
    {
        if (binding == null || anchorManager == null || !anchorManager.enabled || anchorManager.subsystem == null)
            return;

        try
        {
            var result = await anchorManager.TryAddAnchorAsync(pose);
            if (!result.status.IsSuccess() || result.value == null)
                return;

            if (binding.released || appDestroying || this == null)
            {
                RemoveAnchorImmediate(result.value);
                return;
            }

            binding.anchor = result.value;
        }
        catch (Exception)
        {
            // Best-effort anchoring; the point keeps its world pose if the subsystem cannot anchor yet.
        }
    }

    void ReleasePointAnchor(ref MeasurePoint point)
    {
        if (point.anchorBinding == null)
            return;

        ReleaseAnchorBinding(point.anchorBinding);
        point.anchorBinding = null;
    }

    void ReleaseAnchorBinding(AnchorBinding binding)
    {
        if (binding == null)
            return;

        binding.released = true;
        if (binding.anchor != null)
        {
            var anchor = binding.anchor;
            binding.anchor = null;
            RemoveAnchorImmediate(anchor);
        }
    }

    void RemoveAnchorImmediate(ARAnchor anchor)
    {
        if (anchor == null)
            return;

        bool removed = false;
        if (anchorManager != null && anchorManager.enabled && anchorManager.subsystem != null)
        {
            try
            {
                removed = anchorManager.TryRemoveAnchor(anchor);
            }
            catch (Exception)
            {
                removed = false;
            }
        }

        if (!removed && anchor != null && anchor.gameObject != null)
            Destroy(anchor.gameObject);
    }

    void ReleaseChainAnchors(Chain chain)
    {
        if (chain == null)
            return;
        for (int i = 0; i < chain.points.Count; i++)
        {
            var p = chain.points[i];
            ReleasePointAnchor(ref p);
            chain.points[i] = p;
        }
    }

    void ReleaseAreaAnchors(AreaShape area)
    {
        if (area == null)
            return;
        for (int i = 0; i < area.points.Count; i++)
        {
            var p = area.points[i];
            ReleasePointAnchor(ref p);
            area.points[i] = p;
        }
    }

    void ReleaseHeightAnchors(HeightMeasure height)
    {
        if (height == null)
            return;
        ReleasePointAnchor(ref height.basePoint);
        ReleasePointAnchor(ref height.topPoint);
    }

    void ReleaseAllAnchors()
    {
        for (int i = 0; i < chains.Count; i++)
            ReleaseChainAnchors(chains[i]);
        for (int i = 0; i < areas.Count; i++)
            ReleaseAreaAnchors(areas[i]);
        for (int i = 0; i < heights.Count; i++)
            ReleaseHeightAnchors(heights[i]);
        for (int i = 0; i < volumes.Count; i++)
            ReleaseVolumeAnchors(volumes[i]);
    }

    void SyncAnchoredPoints()
    {
        for (int c = 0; c < chains.Count; c++)
        {
            var chain = chains[c];
            for (int i = 0; i < chain.points.Count; i++)
            {
                if (IsDraggedDistancePoint(chain, i))
                    continue;
                var p = chain.points[i];
                if (SyncSinglePoint(ref p))
                    chain.points[i] = p;
            }
        }

        for (int a = 0; a < areas.Count; a++)
        {
            var area = areas[a];
            bool anyMoved = false;
            for (int i = 0; i < area.points.Count; i++)
            {
                if (IsDraggedAreaPoint(area, i))
                    continue;
                var p = area.points[i];
                if (SyncSinglePoint(ref p))
                {
                    area.points[i] = p;
                    anyMoved = true;
                }
            }

            if (anyMoved && area.points.Count >= 3)
                RecalculateAreaPlane(area);
        }

        for (int h = 0; h < heights.Count; h++)
        {
            var height = heights[h];
            if (!height.hasBase || IsDraggedHeightPoint(height, false))
                continue;

            Vector3 oldBase = height.basePoint.position;
            if (SyncSinglePoint(ref height.basePoint))
            {
                if (height.hasTop && !IsDraggedHeightPoint(height, true))
                {
                    Vector3 up = height.up.sqrMagnitude > 0.01f ? height.up.normalized : Vector3.up;
                    float s = Mathf.Max(DragMinHeightMeters, Vector3.Dot(height.topPoint.position - oldBase, up));
                    height.topPoint.position = height.basePoint.position + up * s;
                }
            }
        }

        SyncVolumeAnchors();
    }

    static bool SyncSinglePoint(ref MeasurePoint point)
    {
        var binding = point.anchorBinding;
        if (binding == null || binding.released || binding.anchor == null)
            return false;

        if (binding.anchor.trackingState != TrackingState.Tracking)
            return false;

        var t = binding.anchor.transform;
        if ((t.position - point.position).sqrMagnitude <= AnchorSyncEpsilonSq)
            return false;

        point.position = t.position;
        point.rotation = t.rotation;
        return true;
    }
}
