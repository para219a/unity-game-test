using UnityEngine;

/// <summary>
/// Keeps this RectTransform inside Screen.safeArea so HUD/UI avoid camera cut-outs and rounded corners
/// (the project renders outside the safe area: androidRenderOutsideSafeArea = 1).
/// v1.1.3:
///  - EditorSafeAreaOverride / EditorScreenSizeOverride let the in-editor capture simulate a device with
///    status/navigation bar insets (KIKI_CAPTURE_SAFEAREA="120,144" → SafeArea height 1656px of 1920).
///  - ApplyAll() re-applies every fitter (used by the capture script and by GameManager.RecoverViewState).
///  - A bogus/zero Screen.safeArea (reported from real devices after toggling settings while paused,
///    #50095/#50143) now falls back to the full screen instead of collapsing the whole UI to nothing.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class SafeAreaFitter : MonoBehaviour
{
    /// <summary>Editor capture only: overrides Screen.safeArea (screen pixels, y=0 at the bottom).</summary>
    public static Rect? EditorSafeAreaOverride;

    /// <summary>Editor capture only: overrides Screen.width / Screen.height.</summary>
    public static Vector2? EditorScreenSizeOverride;

    private RectTransform rt;
    private Rect lastSafeArea;
    private float lastWidth;
    private float lastHeight;
    private static bool warnedInvalidSafeArea;

    private static Rect CurrentSafeArea()
    {
        return EditorSafeAreaOverride ?? Screen.safeArea;
    }

    private static Vector2 CurrentScreenSize()
    {
        if (EditorScreenSizeOverride.HasValue)
        {
            return EditorScreenSizeOverride.Value;
        }
        return new Vector2(Screen.width, Screen.height);
    }

    /// <summary>Re-applies every SafeAreaFitter in the scene (v1.1.3).</summary>
    public static void ApplyAll()
    {
        SafeAreaFitter[] fitters = FindObjectsOfType<SafeAreaFitter>();
        for (int i = 0; i < fitters.Length; i++)
        {
            if (fitters[i] != null)
            {
                fitters[i].Apply();
            }
        }
    }

    private void Awake()
    {
        rt = GetComponent<RectTransform>();
        Apply();
    }

    private void Update()
    {
        Rect safeArea = CurrentSafeArea();
        Vector2 screen = CurrentScreenSize();
        if (safeArea != lastSafeArea || screen.x != lastWidth || screen.y != lastHeight)
        {
            Apply();
        }
    }

    public void Apply()
    {
        if (rt == null)
        {
            rt = GetComponent<RectTransform>();
        }
        if (rt == null)
        {
            return;
        }

        Vector2 screen = CurrentScreenSize();
        Rect safeArea = CurrentSafeArea();

        lastSafeArea = safeArea;
        lastWidth = screen.x;
        lastHeight = screen.y;

        if (screen.x <= 0f || screen.y <= 0f)
        {
            return;
        }

        // v1.1.3 (#50095/#50143): a zero / out-of-screen safeArea would collapse the whole UI container.
        // Fall back to the full screen and leave one warning instead.
        bool valid = safeArea.width > 0f && safeArea.height > 0f
            && safeArea.xMin >= -0.5f && safeArea.yMin >= -0.5f
            && safeArea.xMax <= screen.x + 0.5f && safeArea.yMax <= screen.y + 0.5f;
        if (!valid)
        {
            if (!warnedInvalidSafeArea)
            {
                warnedInvalidSafeArea = true;
                Debug.LogWarning("[SafeAreaFitter] Invalid safeArea " + safeArea + " on screen " + screen.x + "x" + screen.y
                    + " — falling back to the full screen rect.");
            }
            safeArea = new Rect(0f, 0f, screen.x, screen.y);
        }

        Vector2 min = new Vector2(safeArea.xMin / screen.x, safeArea.yMin / screen.y);
        Vector2 max = new Vector2(safeArea.xMax / screen.x, safeArea.yMax / screen.y);
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
