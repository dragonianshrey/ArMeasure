using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public partial class MeasureApp
{
    GameObject trackingStatusRoot;
    CanvasGroup trackingStatusGroup;
    Text trackingStatusText;
    string trackingStatusMessage = "";
    float trackingStatusAlpha;

    void EnsureTrackingStatus()
    {
        if (trackingStatusRoot != null)
            return;

        var canvas = chromeCanvas != null ? chromeCanvas : FindFirstObjectByType<Canvas>();
        if (canvas == null)
            return;

        var parent = canvas.transform.Find("SafeArea") ?? canvas.transform;
        trackingStatusRoot = new GameObject("TrackingStatus", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        trackingStatusRoot.transform.SetParent(parent, false);
        var rt = trackingStatusRoot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -18f);
        rt.sizeDelta = new Vector2(620f, 72f);

        var image = trackingStatusRoot.GetComponent<Image>();
        image.color = new Color(0.05f, 0.07f, 0.1f, 0.72f);
        image.raycastTarget = false;
        var pill = FindSprite("Pill") ?? FindSprite("RoundedRect");
        if (pill != null)
        {
            image.sprite = pill;
            image.type = Image.Type.Sliced;
        }

        trackingStatusGroup = trackingStatusRoot.GetComponent<CanvasGroup>();
        trackingStatusGroup.alpha = 0f;
        trackingStatusGroup.blocksRaycasts = false;
        trackingStatusGroup.interactable = false;

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(trackingStatusRoot.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(28f, 8f);
        textRt.offsetMax = new Vector2(-28f, -8f);
        trackingStatusText = textGo.GetComponent<Text>();
        trackingStatusText.font = UiFont();
        trackingStatusText.fontSize = 32;
        trackingStatusText.alignment = TextAnchor.MiddleCenter;
        trackingStatusText.color = new Color(1f, 1f, 1f, 0.95f);
        trackingStatusText.raycastTarget = false;
        trackingStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;
        trackingStatusText.verticalOverflow = VerticalWrapMode.Truncate;
        trackingStatusRoot.SetActive(true);
    }

    void UpdateTrackingStatus()
    {
        EnsureTrackingStatus();
        if (trackingStatusGroup == null)
            return;

        string message = TrackingStatusMessage();
        bool show = !string.IsNullOrEmpty(message) && !captureClean;
        if (show)
            trackingStatusMessage = message;

        if (trackingStatusText != null && !string.IsNullOrEmpty(trackingStatusMessage))
            trackingStatusText.text = trackingStatusMessage;

        float target = show ? 1f : 0f;
        trackingStatusAlpha = Mathf.MoveTowards(trackingStatusAlpha, target, Time.unscaledDeltaTime * 4f);
        trackingStatusGroup.alpha = trackingStatusAlpha;
        if (trackingStatusRoot != null && trackingStatusRoot.activeSelf != (trackingStatusAlpha > 0.01f || show))
            trackingStatusRoot.SetActive(trackingStatusAlpha > 0.01f || show);
    }

    static string TrackingStatusMessage()
    {
        var state = ARSession.state;
        var reason = ARSession.notTrackingReason;

        if (state == ARSessionState.Unsupported)
            return "AR isn't supported on this device";
        if (state == ARSessionState.NeedsInstall || state == ARSessionState.Installing)
            return "Installing AR…";
        if (state < ARSessionState.SessionTracking)
        {
            if (reason == NotTrackingReason.InsufficientLight)
                return "Low light — move to a brighter area";
            if (reason == NotTrackingReason.ExcessiveMotion)
                return "Slow down — moving too fast";
            if (reason == NotTrackingReason.InsufficientFeatures)
                return "Point at a textured surface";
            if (reason == NotTrackingReason.Relocalizing)
                return "Relocalizing…";
            if (reason == NotTrackingReason.CameraUnavailable)
                return "Camera unavailable";
            return "Initializing AR…";
        }

        switch (reason)
        {
            case NotTrackingReason.InsufficientLight:
                return "Low light — move to a brighter area";
            case NotTrackingReason.ExcessiveMotion:
                return "Slow down — moving too fast";
            case NotTrackingReason.InsufficientFeatures:
                return "Point at a textured surface";
            case NotTrackingReason.Relocalizing:
                return "Relocalizing…";
            case NotTrackingReason.Initializing:
                return "Initializing AR…";
            case NotTrackingReason.CameraUnavailable:
                return "Camera unavailable";
            default:
                return null;
        }
    }
}
