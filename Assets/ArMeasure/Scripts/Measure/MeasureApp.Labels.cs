using System.Collections.Generic;
using UnityEngine;

public partial class MeasureApp
{
    const float LabelCollisionPadding = 8f;
    const int LabelCollisionIterations = 8;
    const float LabelOffsetSmooth = 14f;

    struct LabelSlot
    {
        public LabelBadge badge;
        public Vector2 center;
        public Vector2 half;
        public Vector2 offset;
        public bool valid;
    }

    readonly List<LabelSlot> labelSlots = new List<LabelSlot>();
    readonly Vector3[] labelCorners = new Vector3[4];

    void ResolveLabelCollisions()
    {
        if (arCamera == null)
            return;

        labelSlots.Clear();
        for (int i = 0; i < badgePool.Count; i++)
        {
            var badge = badgePool[i];
            if (badge.pivot == null || !badge.pivot.gameObject.activeSelf)
            {
                if (badge.pivot != null)
                    badge.screenOffset = Vector2.zero;
                continue;
            }

            var slot = new LabelSlot { badge = badge, offset = badge.screenOffset };
            var rect = badge.pivot as RectTransform;
            if (rect == null)
                rect = badge.pivot.GetComponent<RectTransform>();
            if (rect == null)
                continue;

            rect.GetWorldCorners(labelCorners);
            float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
            bool behind = false;
            for (int c = 0; c < 4; c++)
            {
                var sp = arCamera.WorldToScreenPoint(labelCorners[c]);
                if (sp.z <= 0f)
                {
                    behind = true;
                    break;
                }
                minX = Mathf.Min(minX, sp.x);
                minY = Mathf.Min(minY, sp.y);
                maxX = Mathf.Max(maxX, sp.x);
                maxY = Mathf.Max(maxY, sp.y);
            }

            var anchorScreen = arCamera.WorldToScreenPoint(badge.anchorPosition);
            if (behind || anchorScreen.z <= 0f)
                continue;

            // Corners include the previous frame's offset only if we had moved the pivot.
            // PlaceBadge resets the pivot to the anchor every frame, so these bounds are the un-offset pill.
            slot.center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            slot.half = new Vector2(Mathf.Max(8f, (maxX - minX) * 0.5f), Mathf.Max(8f, (maxY - minY) * 0.5f));
            slot.valid = true;
            labelSlots.Add(slot);
        }

        int count = labelSlots.Count;
        if (count == 0)
            return;

        Rect safe = Screen.safeArea;
        float pad = LabelCollisionPadding;

        for (int iter = 0; iter < LabelCollisionIterations; iter++)
        {
            for (int i = 0; i < count; i++)
            {
                for (int j = i + 1; j < count; j++)
                {
                    var a = labelSlots[i];
                    var b = labelSlots[j];
                    Vector2 pa = a.center + a.offset;
                    Vector2 pb = b.center + b.offset;
                    float overlapX = (a.half.x + b.half.x + pad) - Mathf.Abs(pa.x - pb.x);
                    float overlapY = (a.half.y + b.half.y + pad) - Mathf.Abs(pa.y - pb.y);
                    if (overlapX <= 0f || overlapY <= 0f)
                        continue;

                    if (overlapX < overlapY)
                    {
                        float dir = pa.x - pb.x;
                        if (Mathf.Abs(dir) < 0.01f)
                            dir = (i % 2 == 0) ? -1f : 1f;
                        float push = overlapX * 0.5f * Mathf.Sign(dir);
                        a.offset.x += push;
                        b.offset.x -= push;
                    }
                    else
                    {
                        float dir = pa.y - pb.y;
                        if (Mathf.Abs(dir) < 0.01f)
                            dir = (i % 2 == 0) ? 1f : -1f;
                        float push = overlapY * 0.5f * Mathf.Sign(dir);
                        a.offset.y += push;
                        b.offset.y -= push;
                    }

                    labelSlots[i] = a;
                    labelSlots[j] = b;
                }
            }

            for (int i = 0; i < count; i++)
            {
                var slot = labelSlots[i];
                Vector2 p = slot.center + slot.offset;
                float minX = safe.xMin + slot.half.x + 4f;
                float maxX = safe.xMax - slot.half.x - 4f;
                float minY = safe.yMin + slot.half.y + 4f;
                float maxY = safe.yMax - slot.half.y - 4f;
                if (minX > maxX) { minX = maxX = safe.center.x; }
                if (minY > maxY) { minY = maxY = safe.center.y; }
                p.x = Mathf.Clamp(p.x, minX, maxX);
                p.y = Mathf.Clamp(p.y, minY, maxY);
                slot.offset = p - slot.center;
                labelSlots[i] = slot;
            }
        }

        float blend = 1f - Mathf.Exp(-LabelOffsetSmooth * Time.deltaTime);
        for (int i = 0; i < count; i++)
        {
            var slot = labelSlots[i];
            var badge = slot.badge;
            badge.screenOffset = Vector2.Lerp(badge.screenOffset, slot.offset, blend);
            if (badge.screenOffset.sqrMagnitude < 0.05f && slot.offset.sqrMagnitude < 0.05f)
                badge.screenOffset = Vector2.zero;

            float distance = Vector3.Distance(arCamera.transform.position, badge.anchorPosition);
            distance = Mathf.Max(distance, 0.05f);
            float worldHeight = 2f * distance * Mathf.Tan(arCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float worldPerPixel = worldHeight / Mathf.Max(Screen.height, 1);
            Vector3 shift = arCamera.transform.right * (badge.screenOffset.x * worldPerPixel)
                            + arCamera.transform.up * (badge.screenOffset.y * worldPerPixel);
            badge.pivot.position = badge.anchorPosition + shift;
        }
    }
}
