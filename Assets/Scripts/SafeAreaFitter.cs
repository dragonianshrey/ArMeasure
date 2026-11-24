using UnityEngine;

/// <summary>
/// Stretches a full-screen RectTransform to the device safe area (notches, nav bars).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class SafeAreaFitter : MonoBehaviour
{
    RectTransform rt;
    Rect lastSafeArea;
    Vector2Int lastResolution;
    bool applying;

    void OnEnable()
    {
        Apply();
    }

    void OnRectTransformDimensionsChange()
    {
        if (!applying)
            Apply();
    }

    void Update()
    {
        if (Screen.safeArea != lastSafeArea || Screen.width != lastResolution.x || Screen.height != lastResolution.y)
            Apply();
    }

    void Apply()
    {
        if (applying)
            return;
        if (rt == null)
            rt = transform as RectTransform;
        if (rt == null)
            return;

        var sa = Screen.safeArea;
        float w = Mathf.Max(Screen.width, 1);
        float h = Mathf.Max(Screen.height, 1);
        var min = new Vector2(sa.xMin / w, sa.yMin / h);
        var max = new Vector2(sa.xMax / w, sa.yMax / h);

        if (lastSafeArea == sa
            && lastResolution.x == Screen.width
            && lastResolution.y == Screen.height
            && rt.anchorMin == min
            && rt.anchorMax == max
            && rt.offsetMin == Vector2.zero
            && rt.offsetMax == Vector2.zero)
            return;

        lastSafeArea = sa;
        lastResolution = new Vector2Int(Screen.width, Screen.height);

        applying = true;
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        applying = false;
    }
}
