using System;
using System.Collections;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

/// <summary>
/// Saves a JPEG to Pictures/ArMeasure and opens the system share sheet.
/// Uses MediaStore on Android 10+ and a FileProvider fallback on older APIs.
/// No third-party plugins.
/// </summary>
public static class AndroidShare
{
    public static IEnumerator SaveAndShare(byte[] jpeg, string displayName, Action<string> onDone)
    {
        if (jpeg == null || jpeg.Length == 0)
        {
            onDone?.Invoke("empty image");
            yield break;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        if (NeedsLegacyStoragePermission() && !Permission.HasUserAuthorizedPermission(Permission.ExternalStorageWrite))
        {
            Permission.RequestUserPermission(Permission.ExternalStorageWrite);
            float until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until
                   && !Permission.HasUserAuthorizedPermission(Permission.ExternalStorageWrite))
                yield return null;

            if (!Permission.HasUserAuthorizedPermission(Permission.ExternalStorageWrite))
            {
                onDone?.Invoke("storage permission denied");
                yield break;
            }
        }

        string result = "unknown";
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var helper = new AndroidJavaClass("com.shreyas.armeasure.ShareHelper"))
            {
                result = helper.CallStatic<string>("saveJpegAndShare", activity, jpeg, displayName);
            }
        }
        catch (Exception ex)
        {
            result = ex.Message;
        }

        onDone?.Invoke(result);
#else
        onDone?.Invoke("share is only available on an Android device");
        yield break;
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    static bool NeedsLegacyStoragePermission()
    {
        try
        {
            using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                return version.GetStatic<int>("SDK_INT") < 29;
        }
        catch
        {
            return false;
        }
    }
#endif
}
