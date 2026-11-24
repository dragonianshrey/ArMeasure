using System;
using UnityEngine;

/// <summary>
/// Short, light Android vibration for placement feedback.
/// </summary>
public static class AndroidHaptics
{
    const long DurationMs = 25;
    const int Amplitude = 70;

    public static void LightTap()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator"))
            {
                if (vibrator == null)
                    return;

                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    int sdk = version.GetStatic<int>("SDK_INT");
                    if (sdk >= 26)
                    {
                        using (var effectClass = new AndroidJavaClass("android.os.VibrationEffect"))
                        using (var effect = effectClass.CallStatic<AndroidJavaObject>("createOneShot", DurationMs, Amplitude))
                            vibrator.Call("vibrate", effect);
                    }
                    else
                    {
                        vibrator.Call("vibrate", DurationMs);
                    }
                }
            }
        }
        catch (Exception)
        {
            // Haptics are best-effort; measuring still works if vibration is unavailable.
        }
#endif
    }
}
