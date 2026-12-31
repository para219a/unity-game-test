using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Pill-shaped ON/OFF switch used in the settings popup.
/// The root Image is the track; a child named "Knob" slides left/right and the track tint
/// shows pink (ON) or grey (OFF). Toggle state lives in SettingsStore, this only draws it.
/// </summary>
public class SwitchToggle : MonoBehaviour
{
    [SerializeField] private bool isOn = true;

    private RectTransform knob;
    private Image track;

    private static readonly Color OnColor = new Color32(255, 143, 184, 255);
    private static readonly Color OffColor = new Color32(203, 196, 210, 255);

    public bool IsOn { get { return isOn; } }

    private void Awake()
    {
        Apply();
    }

    public void SetOn(bool on)
    {
        isOn = on;
        Apply();
    }

    public void Apply()
    {
        if (knob == null)
        {
            knob = transform.Find("Knob") as RectTransform;
        }
        if (track == null)
        {
            track = GetComponent<Image>();
        }
        if (track != null)
        {
            track.color = isOn ? OnColor : OffColor;
        }
        RectTransform self = transform as RectTransform;
        if (knob != null && self != null)
        {
            float w = self.sizeDelta.x;
            float h = self.sizeDelta.y;
            float knobSize = Mathf.Max(8f, h - 14f);
            knob.anchorMin = new Vector2(0f, 0.5f);
            knob.anchorMax = new Vector2(0f, 0.5f);
            knob.pivot = new Vector2(0.5f, 0.5f);
            knob.sizeDelta = new Vector2(knobSize, knobSize);
            float x = isOn ? w - knobSize * 0.5f - 7f : knobSize * 0.5f + 7f;
            knob.anchoredPosition = new Vector2(x, 0f);
        }
    }
}
