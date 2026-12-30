using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public partial class MeasureApp
{
    const float LoupeZoom = 2.7f;
    const float LoupeScreenMargin = 14f;

    GameObject loupeRoot;
    RectTransform loupeRect;
    RawImage loupeImage;
    Material loupeMatInstance;
    Texture2D loupeTexture;
    int loupeCropSize;
    Vector2 loupeTargetScreenPos;
    bool loupeVisible;
    Coroutine loupeCoroutine;

    void EnsureLoupeUi()
    {
        if (loupeRoot != null)
            return;

        var canvas = chromeCanvas != null ? chromeCanvas : FindFirstObjectByType<Canvas>();
        if (canvas == null)
            return;

        loupeRoot = new GameObject("DragLoupe", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        loupeRoot.transform.SetParent(canvas.transform, false);
        loupeRect = loupeRoot.GetComponent<RectTransform>();
        loupeRect.anchorMin = Vector2.zero;
        loupeRect.anchorMax = Vector2.zero;
        loupeRect.pivot = new Vector2(0.5f, 0.5f);

        loupeImage = loupeRoot.GetComponent<RawImage>();
        loupeImage.raycastTarget = false;
        loupeImage.color = Color.white;

        var baseMat = loupeMaterial != null ? loupeMaterial : (Resources.Load<Material>("LoupeCircle") ?? FindMaterial("LoupeCircle"));
        if (baseMat != null)
        {
            loupeMatInstance = new Material(baseMat);
            loupeImage.material = loupeMatInstance;
        }

        loupeRoot.SetActive(false);
    }

    void ShowLoupeAt(Vector2 targetScreenPos)
    {
        if (captureClean)
        {
            HideLoupe();
            return;
        }

        EnsureLoupeUi();
        if (loupeRoot == null)
            return;

        loupeTargetScreenPos = targetScreenPos;
        loupeVisible = true;
        UpdateLoupeLayout(targetScreenPos);

        if (!loupeRoot.activeSelf)
            loupeRoot.SetActive(true);

        if (loupeCoroutine == null && isActiveAndEnabled)
            loupeCoroutine = StartCoroutine(LoupeCaptureRoutine());
    }

    void HideLoupe()
    {
        loupeVisible = false;
        if (loupeCoroutine != null)
        {
            StopCoroutine(loupeCoroutine);
            loupeCoroutine = null;
        }

        if (loupeRoot != null && loupeRoot.activeSelf)
            loupeRoot.SetActive(false);
    }

    void UpdateLoupeLayout(Vector2 targetScreenPos)
    {
        if (loupeRect == null)
            return;

        float diameterPx = Mathf.Clamp(Screen.width * 0.20f, 136f, 220f);
        int desiredCrop = Mathf.Clamp(Mathf.RoundToInt(diameterPx / LoupeZoom), 48, 96);
        if (loupeTexture == null || loupeCropSize != desiredCrop)
        {
            if (loupeTexture != null)
                Destroy(loupeTexture);
            loupeCropSize = desiredCrop;
            loupeTexture = new Texture2D(loupeCropSize, loupeCropSize, TextureFormat.RGB24, false);
            loupeTexture.filterMode = FilterMode.Bilinear;
            loupeTexture.wrapMode = TextureWrapMode.Clamp;
            if (loupeImage != null)
                loupeImage.texture = loupeTexture;
        }

        Rect safe = Screen.safeArea;
        float halfD = diameterPx * 0.5f;
        float minX = safe.xMin + halfD + LoupeScreenMargin;
        float maxX = safe.xMax - halfD - LoupeScreenMargin;
        float minY = safe.yMin + halfD + LoupeScreenMargin;
        float maxY = safe.yMax - halfD - LoupeScreenMargin;
        if (minX > maxX) minX = maxX = safe.center.x;
        if (minY > maxY) minY = maxY = safe.center.y;

        // Prefer placing the loupe above the finger/target so the user's thumb does not cover it.
        float offsetDist = diameterPx * 1.15f;
        Vector2 center = new Vector2(
            Mathf.Clamp(targetScreenPos.x, minX, maxX),
            Mathf.Clamp(targetScreenPos.y + offsetDist, minY, maxY)
        );

        // If clamping near the top edge causes the loupe to overlap the capture crop, shift to the side or below.
        float minClear = halfD + loupeCropSize * 0.55f + 8f;
        if (Vector2.Distance(center, targetScreenPos) < minClear)
        {
            float sideDir = targetScreenPos.x > safe.center.x ? -1f : 1f;
            Vector2 sideCenter = new Vector2(
                Mathf.Clamp(targetScreenPos.x + sideDir * offsetDist, minX, maxX),
                Mathf.Clamp(targetScreenPos.y, minY, maxY)
            );
            if (Vector2.Distance(sideCenter, targetScreenPos) >= minClear)
            {
                center = sideCenter;
            }
            else
            {
                center = new Vector2(
                    Mathf.Clamp(targetScreenPos.x, minX, maxX),
                    Mathf.Clamp(targetScreenPos.y - offsetDist, minY, maxY)
                );
            }
        }

        var canvas = chromeCanvas != null ? chromeCanvas : FindFirstObjectByType<Canvas>();
        float scale = canvas != null && canvas.scaleFactor > 0.001f ? canvas.scaleFactor : 1f;
        loupeRect.sizeDelta = new Vector2(diameterPx / scale, diameterPx / scale);
        loupeRect.anchoredPosition = center / scale;
    }

    IEnumerator LoupeCaptureRoutine()
    {
        var waitEnd = new WaitForEndOfFrame();
        while (loupeVisible && isDraggingPoint && !captureClean)
        {
            yield return waitEnd;
            if (!loupeVisible || !isDraggingPoint || captureClean || loupeTexture == null)
                break;

            int size = loupeCropSize;
            int maxX = Mathf.Max(0, Screen.width - size);
            int maxY = Mathf.Max(0, Screen.height - size);
            if (Screen.width < size || Screen.height < size)
                continue;

            float rawX = loupeTargetScreenPos.x - size * 0.5f;
            float rawY = loupeTargetScreenPos.y - size * 0.5f;
            int rx = Mathf.Clamp(Mathf.RoundToInt(rawX), 0, maxX);
            int ry = Mathf.Clamp(Mathf.RoundToInt(rawY), 0, maxY);

            loupeTexture.ReadPixels(new Rect(rx, ry, size, size), 0, 0, false);
            loupeTexture.Apply(false, false);

            if (loupeMatInstance != null)
            {
                float offX = (loupeTargetScreenPos.x - (rx + size * 0.5f)) / size;
                float offY = (loupeTargetScreenPos.y - (ry + size * 0.5f)) / size;
                loupeMatInstance.SetVector("_CenterOffset", new Vector4(offX, offY, 0f, 0f));
            }
        }

        loupeCoroutine = null;
    }

    void CleanupLoupeResources()
    {
        HideLoupe();
        if (loupeTexture != null)
        {
            Destroy(loupeTexture);
            loupeTexture = null;
        }

        if (loupeMatInstance != null)
        {
            Destroy(loupeMatInstance);
            loupeMatInstance = null;
        }
    }
}
