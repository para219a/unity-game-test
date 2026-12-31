using System;
using UnityEngine;

/// <summary>
/// Haptic feedback wrapper.
/// - Collision uses Handheld.Vibrate() (Unity automatically adds the VIBRATE permission when this API is referenced).
/// - Coin / button feedback uses a short Android Vibrator one-shot with safe try/catch.
/// </summary>
public static class VibrationHelper
{
    private static AndroidJavaObject vibrator;
    private static bool initialized;
    private static bool hasVibrator;

    public static void Init()
    {
        if (initialized)
        {
            return;
        }
        initialized = true;

        try
        {
            if (Application.platform != RuntimePlatform.Android)
            {
                return;
            }

            using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            {
                AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity != null)
                {
                    vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    if (vibrator != null)
                    {
                        hasVibrator = vibrator.Call<bool>("hasVibrator");
                    }
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Vibration] init skipped: " + e.Message);
        }
    }

    /// <summary>Short tick for buttons (12 ms, light amplitude).</summary>
    public static void Tap()
    {
        if (!SettingsStore.VibrationOn)
        {
            return;
        }
        OneShot(12L, 110);
    }

    /// <summary>Short confirming buzz for coin pickup (18 ms, medium amplitude).</summary>
    public static void Coin()
    {
        if (!SettingsStore.VibrationOn)
        {
            return;
        }
        OneShot(18L, 170);
    }

    /// <summary>Collision vibration (Handheld.Vibrate).</summary>
    public static void Collision()
    {
        if (!SettingsStore.VibrationOn)
        {
            return;
        }
        try
        {
            Handheld.Vibrate();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Vibration] Handheld.Vibrate failed: " + e.Message);
        }
    }

    /// <summary>Longer confirming buzz when fever mode starts.</summary>
    public static void Fever()
    {
        if (!SettingsStore.VibrationOn)
        {
            return;
        }
        OneShot(45L, 220);
    }

    private static void OneShot(long milliseconds, int amplitude)
    {
        if (!initialized)
        {
            Init();
        }

        if (Application.platform != RuntimePlatform.Android)
        {
            return;
        }

        try
        {
            if (vibrator == null || !hasVibrator)
            {
                return;
            }

            using (AndroidJavaClass version = new AndroidJavaClass("android.os.Build$VERSION"))
            {
                int sdkInt = version.GetStatic<int>("SDK_INT");
                if (sdkInt >= 26)
                {
                    using (AndroidJavaClass effectClass = new AndroidJavaClass("android.os.VibrationEffect"))
                    {
                        AndroidJavaObject effect = effectClass.CallStatic<AndroidJavaObject>("createOneShot", milliseconds, amplitude);
                        vibrator.Call("vibrate", effect);
                        if (effect != null)
                        {
                            effect.Dispose();
                        }
                    }
                }
                else
                {
                    vibrator.Call("vibrate", milliseconds);
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Vibration] one-shot failed: " + e.Message);
        }
    }
}
