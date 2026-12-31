using UnityEngine;

/// <summary>
/// Keeps this RectTransform inside Screen.safeArea so HUD/UI avoid camera cut-outs and rounded corners
/// (the project renders outside the safe area: androidRenderOutsideSafeArea = 1).
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class SafeAreaFitter : MonoBehaviour
{
    private RectTransform rt;
    private Rect lastSafeArea;
    private int lastWidth;
    private int lastHeight;

    private void Awake()
    {
        rt = GetComponent<RectTransform>();
        Apply();
    }

    private void Update()
    {
        if (Screen.safeArea != lastSafeArea || Screen.width != lastWidth || Screen.height != lastHeight)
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

        lastSafeArea = Screen.safeArea;
        lastWidth = Screen.width;
        lastHeight = Screen.height;
        if (Screen.width <= 0 || Screen.height <= 0)
        {
            return;
        }

        Vector2 min = new Vector2(lastSafeArea.xMin / Screen.width, lastSafeArea.yMin / Screen.height);
        Vector2 max = new Vector2(lastSafeArea.xMax / Screen.width, lastSafeArea.yMax / Screen.height);
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
