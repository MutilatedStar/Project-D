using UnityEngine;

/// <summary>
/// Places the two health bars: Free, Mirror or Auto Snap. Add ONE of these anywhere in the scene (the HUD object is a
/// good home). Everything about placement is described on CoopHudLayout, which it is built on.
///
/// It also holds the settings for what the bars SHOW (the number text and the health colours). Both bars use them, and
/// CoopHealthbarStatus (added to each bar by CoopHealthbarBinder) does the drawing.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]   // after SplitScreenCamera has moved the views this frame
public class CoopHealthbarLayout : CoopHudLayout
{
    [Header("Health Text")]
    [Tooltip("Show health as a percentage, 100% down to 0%.")]
    public bool showHealthPercent = true;

    [Tooltip("Show current health out of max, for example 75 / 100. Can be on together with the percentage.")]
    public bool showCurrentAndMax = false;

    [Tooltip("Text height compared to the bar's thickness.")]
    [Range(0.3f, 1.5f)] public float healthTextSize = 0.8f;

    [Tooltip("Leave empty to use Unity's built-in font.")]
    public Font healthTextFont;

    [Header("Health Colours")]
    [Tooltip("ON: colours fade into each other. OFF: they change instantly.")]
    public bool smoothColorTransition = false;

    [Min(0.05f)] public float colorFadeSeconds = 0.3f;

    public Color healthyColor = new Color(0.2f, 0.85f, 0.25f);
    public Color warningColor = new Color(1f, 0.85f, 0.1f);
    public Color dangerColor = new Color(0.9f, 0.15f, 0.12f);
    public Color emptyColor = Color.black;

    [Tooltip("Yellow at this percent and below.")]
    [Range(0f, 100f)] public float yellowAtPercent = 50f;

    [Tooltip("Red at this percent and below.")]
    [Range(0f, 100f)] public float redAtPercent = 20f;

    [Tooltip("Red starts blinking at this percent and below.")]
    [Range(0f, 100f)] public float blinkAtPercent = 5f;

    [Min(0.5f)] public float blinksPerSecond = 4f;

    // No Awake/Update/LateUpdate here on purpose: they could hide the ones CoopHudLayout uses to place the bars.

    protected override HudGroup Group { get { return HudGroup.Health; } }
    protected override string ButtonPrefix { get { return "Health Bars"; } }
}
