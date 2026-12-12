using UnityEngine;
using UnityEngine.UI;
using Ilumisoft.HealthSystem;
using Ilumisoft.HealthSystem.UI;

/// <summary>
/// Draws the health number and colours one health bar, using the settings on CoopHealthbarLayout.
/// CoopHealthbarBinder adds it to each bar by itself, so there is nothing to set up.
/// The number and colour follow the real health right away (the bar's width still animates as before).
/// </summary>
[RequireComponent(typeof(Healthbar))]
[DefaultExecutionOrder(-10)]   // before HealthbarHealingEffect, so its glow picks up this frame's colour
public class CoopHealthbarStatus : MonoBehaviour
{
    private const float TextUnits = 100f;   // the text is built at this height, then scaled to fit any size of bar

    private Healthbar bar;
    private CoopHealthbarLayout settings;
    private Image blackout;   // paints the empty bar black (the fill has no width at 0, so colouring it shows nothing)
    private Text label;

    private Color from, to, shown;
    private float fade;
    private float blackAmount;
    private bool first = true;

    private void Awake()
    {
        bar = GetComponent<Healthbar>();
    }

    private void OnEnable()
    {
        first = true;   // a bar coming back (respawn) starts on the right colour, with no fade from the old one
    }

    private void LateUpdate()
    {
        Image fill = bar.FillImage;
        HealthComponent health = bar.Health;
        if (fill == null || health == null || health.MaxHealth <= 0f) return;

        if (settings == null) settings = FindLayout();
        if (settings == null) return;

        if (label == null) Build(fill);

        float current = Mathf.Clamp(health.CurrentHealth, 0f, health.MaxHealth);
        float percent = current / health.MaxHealth * 100f;
        bool empty = current <= 0f;

        UpdateColor(fill, percent, empty);
        UpdateText(fill, current, health.MaxHealth, percent);
        first = false;
    }

    private void UpdateColor(Image fill, float percent, bool empty)
    {
        const float slack = 0.001f;   // so exactly 50 / 20 / 5 counts despite float rounding

        Color target = empty ? settings.emptyColor
                     : percent <= settings.redAtPercent + slack ? settings.dangerColor
                     : percent <= settings.yellowAtPercent + slack ? settings.warningColor
                     : settings.healthyColor;

        bool smooth = settings.smoothColorTransition && !first;
        float step = Time.deltaTime / Mathf.Max(0.05f, settings.colorFadeSeconds);

        if (first)
        {
            from = to = shown = target;
            fade = 1f;
        }
        else if (target != to)
        {
            from = shown;
            to = target;
            fade = 0f;
        }

        fade = smooth ? Mathf.MoveTowards(fade, 1f, step) : 1f;
        shown = Color.Lerp(from, to, fade);

        Color drawn = shown;
        if (!empty && percent <= settings.blinkAtPercent + slack && Mathf.Repeat(Time.time * settings.blinksPerSecond, 1f) >= 0.5f)
        {
            drawn.a *= 0.15f;
        }
        fill.color = drawn;

        float goal = empty ? 1f : 0f;
        blackAmount = smooth ? Mathf.MoveTowards(blackAmount, goal, step) : goal;

        Color black = settings.emptyColor;
        black.a *= blackAmount;
        blackout.color = black;
        blackout.enabled = blackAmount > 0f;
    }

    private void UpdateText(Image fill, float current, float max, float percent)
    {
        bool showPercent = settings.showHealthPercent;
        bool showAmount = settings.showCurrentAndMax;

        label.enabled = showPercent || showAmount;
        if (!label.enabled) return;

        // Round up, so a player with a sliver of health never reads 0.
        string percentText = Mathf.CeilToInt(percent - 0.001f) + "%";
        string amountText = Mathf.CeilToInt(current - 0.001f) + " / " + Mathf.CeilToInt(max - 0.001f);

        label.text = showPercent && showAmount ? percentText + "  (" + amountText + ")"
                   : showPercent ? percentText
                   : amountText;

        Rect rect = fill.rectTransform.rect;
        float thickness = Mathf.Min(rect.width, rect.height);
        float length = Mathf.Max(rect.width, rect.height);
        float scale = thickness * settings.healthTextSize / TextUnits;
        if (scale <= 0f) return;

        RectTransform rt = label.rectTransform;
        rt.localScale = new Vector3(scale, scale, 1f);
        rt.sizeDelta = new Vector2(length / scale, TextUnits * 1.2f);
        rt.SetAsLastSibling();   // stay on top of the healing effect
    }

    private void Build(Image fill)
    {
        GameObject black = new GameObject("HealthEmptyBlack", typeof(RectTransform), typeof(Image));
        RectTransform br = (RectTransform)black.transform;
        br.SetParent(fill.rectTransform, false);
        br.anchorMin = Vector2.zero;
        br.anchorMax = Vector2.one;
        br.offsetMin = br.offsetMax = Vector2.zero;

        blackout = black.GetComponent<Image>();
        blackout.sprite = fill.sprite;   // same shape as the bar (rounded corners stay rounded)
        blackout.type = fill.sprite != null && fill.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        blackout.raycastTarget = false;
        blackout.enabled = false;

        GameObject text = new GameObject("HealthText", typeof(RectTransform), typeof(Text), typeof(Outline));
        text.transform.SetParent(fill.rectTransform, false);

        label = text.GetComponent<Text>();
        label.font = settings.healthTextFont != null ? settings.healthTextFont : BuiltInFont();
        label.fontSize = Mathf.RoundToInt(TextUnits * 0.85f);
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.color = Color.white;
        label.raycastTarget = false;

        Outline outline = text.GetComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(4f, -4f);   // keeps white text readable on yellow
    }

    private static Font BuiltInFont()
    {
#if UNITY_2022_2_OR_NEWER
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
        return Resources.GetBuiltinResource<Font>("Arial.ttf");
#endif
    }

    private static CoopHealthbarLayout FindLayout()
    {
#if UNITY_2023_1_OR_NEWER
        return FindFirstObjectByType<CoopHealthbarLayout>();
#else
        return FindObjectOfType<CoopHealthbarLayout>();
#endif
    }
}
