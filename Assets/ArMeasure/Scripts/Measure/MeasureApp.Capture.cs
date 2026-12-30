using System.Collections;
using UnityEngine;

public partial class MeasureApp
{
    public void CaptureAndShare()
    {
        if (captureInProgress)
            return;
        StartCoroutine(CaptureAndShareRoutine());
    }

    IEnumerator CaptureAndShareRoutine()
    {
        captureInProgress = true;
        SetChromeVisible(false);
        BeginCleanCapture();
        yield return null;
        // Runs after Update, before this frame is rendered, so visualizers cannot turn overlays back on.
        ApplyCaptureHide();
        yield return new WaitForEndOfFrame();

        Texture2D tex = null;
        byte[] jpeg = null;
        try
        {
            tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex != null)
            {
                jpeg = tex.EncodeToJPG(90);
                if (HasCompletedMeasurement())
                    SaveCurrentMeasurementToHistory(tex);
            }
        }
        finally
        {
            if (tex != null)
                Destroy(tex);
            EndCleanCapture();
            SetChromeVisible(true);
        }

        if (jpeg == null || jpeg.Length == 0)
        {
            ShowTemporaryHint("Couldn't capture the screen");
            captureInProgress = false;
            yield break;
        }

        string name = "ArMeasure_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".jpg";
        string result = null;
        yield return AndroidShare.SaveAndShare(jpeg, name, r => result = r);

        if (result != "ok")
        {
            Debug.LogError("[ArMeasure] Share failed: " + result);
            if (Application.isEditor)
                ShowTemporaryHint("Share is available on the phone");
            else
                ShowTemporaryHint(ShortShareHint(result));
        }

        captureInProgress = false;
    }


    static string ShortShareHint(string result)
    {
        if (string.IsNullOrEmpty(result))
            return "Couldn't share";
        if (result.Length > 90)
            return result.Substring(0, 90);
        return result;
    }

    void SetChromeVisible(bool visible)
    {
        if (chromeCanvas != null)
            chromeCanvas.enabled = visible;
        else
        {
            var canvas = GameObject.Find("MeasureCanvas");
            if (canvas != null)
                canvas.SetActive(visible);
        }
    }

    void ShowTemporaryHint(string message)
    {
        var target = modeHint != null ? modeHint : scanHint;
        if (target == null)
            return;
        StopCoroutine(nameof(TemporaryHintRoutine));
        StartCoroutine(TemporaryHintRoutine(target, message));
    }

    IEnumerator TemporaryHintRoutine(UnityEngine.UI.Text target, string message)
    {
        if (target == null)
            yield break;
        string previous = target.text;
        bool wasActive = target.gameObject.activeSelf;
        target.text = message;
        target.gameObject.SetActive(true);
        var c = target.color;
        c.a = 1f;
        target.color = c;
        yield return new WaitForSecondsRealtime(2.4f);
        if (target != null)
        {
            target.text = previous;
            target.gameObject.SetActive(wasActive);
            UpdateModeHint();
        }
    }

    bool captureClean;
    bool reticleRendererWasEnabled;
    bool snapHaloWasActive;
    bool scanHintWasActive;
    bool trackingStatusWasActive;
    readonly System.Collections.Generic.List<Renderer> hiddenPlaneRenderers = new System.Collections.Generic.List<Renderer>();
    float planeAlphaBeforeCapture = 1f;

    void BeginCleanCapture()
    {
        CancelActiveTouch();
        HideLoupe();
        captureClean = true;
        reticleRendererWasEnabled = reticleRenderer != null && reticleRenderer.enabled;
        snapHaloWasActive = snapHalo != null && snapHalo.gameObject.activeSelf;
        scanHintWasActive = scanHint != null && scanHint.gameObject.activeSelf;
        trackingStatusWasActive = trackingStatusRoot != null && trackingStatusRoot.activeSelf;
        planeAlphaBeforeCapture = planeOverlayAlpha;
        ApplyCaptureHide();
    }

    void ApplyCaptureHide()
    {
        if (!captureClean)
            return;

        if (reticleRenderer != null)
            reticleRenderer.enabled = false;
        if (reticle != null)
        {
            var renderer = reticle.GetComponent<MeshRenderer>();
            if (renderer != null)
                renderer.enabled = false;
        }
        if (snapHalo != null)
            snapHalo.gameObject.SetActive(false);
        if (scanHint != null)
            scanHint.gameObject.SetActive(false);
        if (trackingStatusRoot != null)
            trackingStatusRoot.SetActive(false);
        if (historyTopBarRoot != null)
            historyTopBarRoot.SetActive(false);
        HideLoupe();

        Shader.SetGlobalFloat(PlaneAlphaGlobal, 0f);

        if (planeManager != null)
        {
            foreach (var plane in planeManager.trackables)
            {
                if (plane == null)
                    continue;
                var renderers = plane.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    var renderer = renderers[i];
                    if (renderer == null || !renderer.enabled)
                        continue;
                    renderer.enabled = false;
                    if (!hiddenPlaneRenderers.Contains(renderer))
                        hiddenPlaneRenderers.Add(renderer);
                }
            }
        }
    }

    void EndCleanCapture()
    {
        captureClean = false;
        Shader.SetGlobalFloat(PlaneAlphaGlobal, planeAlphaBeforeCapture);

        for (int i = 0; i < hiddenPlaneRenderers.Count; i++)
        {
            if (hiddenPlaneRenderers[i] != null)
                hiddenPlaneRenderers[i].enabled = true;
        }
        hiddenPlaneRenderers.Clear();

        if (reticleRenderer != null)
            reticleRenderer.enabled = reticleRendererWasEnabled;
        if (snapHalo != null)
            snapHalo.gameObject.SetActive(snapHaloWasActive);
        if (scanHint != null)
            scanHint.gameObject.SetActive(scanHintWasActive);
        if (trackingStatusRoot != null)
            trackingStatusRoot.SetActive(trackingStatusWasActive);
        RefreshHistoryTopPills();
    }
}
