using System;
using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// Writes a JPEG or CSV to the app cache, then asks the native ShareHelper to
/// open the Android share sheet (FileProvider) and best-effort save JPEGs to Pictures/ArMeasure.
/// </summary>
public static class AndroidShare
{
    const string LogTag = "ArMeasure";

    public static IEnumerator SaveAndShare(byte[] jpeg, string displayName, Action<string> onDone)
    {
        if (jpeg == null || jpeg.Length == 0)
        {
            onDone?.Invoke("empty image");
            yield break;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        string path;
        try
        {
            Directory.CreateDirectory(Application.temporaryCachePath);
            path = Path.Combine(Application.temporaryCachePath, displayName);
            File.WriteAllBytes(path, jpeg);
        }
        catch (Exception ex)
        {
            LogError("Failed to write temp JPEG", ex);
            onDone?.Invoke("couldn't write temp file");
            yield break;
        }

        string result = "unknown";
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var helper = new AndroidJavaClass("com.shreyas.armeasure.ShareHelper"))
            {
                result = helper.CallStatic<string>("shareJpeg", activity, path, displayName);
            }
        }
        catch (Exception ex)
        {
            LogError("Share JNI failed", ex);
            result = ShortReason(ex);
        }

        onDone?.Invoke(string.IsNullOrEmpty(result) ? "unknown" : result);
        yield break;
#else
        onDone?.Invoke("share is only available on an Android device");
        yield break;
#endif
    }

    public static IEnumerator ShareFile(string filePath, string mimeType, string chooserTitle, Action<string> onDone)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            onDone?.Invoke("export file missing");
            yield break;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        string result = "unknown";
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var helper = new AndroidJavaClass("com.shreyas.armeasure.ShareHelper"))
            {
                result = helper.CallStatic<string>("shareFile", activity, filePath, mimeType ?? "text/csv", chooserTitle ?? "Export measurements");
            }
        }
        catch (Exception ex)
        {
            LogError("ShareFile JNI failed", ex);
            result = ShortReason(ex);
        }

        onDone?.Invoke(string.IsNullOrEmpty(result) ? "unknown" : result);
        yield break;
#else
        onDone?.Invoke("export is only available on an Android device");
        yield break;
#endif
    }

    static void LogError(string message, Exception ex)
    {
        Debug.LogError("[" + LogTag + "] " + message + ": " + ex);
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var log = new AndroidJavaClass("android.util.Log"))
                log.CallStatic<int>("e", LogTag, message + ": " + ex);
        }
        catch
        {
        }
#endif
    }

    static string ShortReason(Exception ex)
    {
        if (ex == null)
            return "unknown error";
        string msg = ex.Message;
        if (string.IsNullOrEmpty(msg))
            return ex.GetType().Name;
        msg = msg.Replace('\n', ' ').Trim();
        const string prefix = "java.lang.ClassNotFoundException:";
        if (msg.IndexOf(prefix, StringComparison.OrdinalIgnoreCase) >= 0)
            return "share helper missing from APK";
        if (msg.Length > 80)
            msg = msg.Substring(0, 80);
        return msg;
    }
}
