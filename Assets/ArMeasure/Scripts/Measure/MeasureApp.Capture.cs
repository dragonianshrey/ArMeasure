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
        yield return null;
        yield return new WaitForEndOfFrame();

        Texture2D tex = null;
        byte[] jpeg = null;
        try
        {
            tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex != null)
                jpeg = tex.EncodeToJPG(90);
        }
        finally
        {
            if (tex != null)
                Destroy(tex);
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
}
