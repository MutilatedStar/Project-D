using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Ilumisoft.HealthSystem;
using Ilumisoft.HealthSystem.UI;

/// <summary>
/// Draws the health number and colours one health bar, using the settings on CoopHealthbarLayout.
/// CoopHealthbarBinder adds it to each bar by itself, so there is nothing to set up.
///   - The fill art is turned black and white first (a runtime copy), so the health colour comes out true.
///   - The text sits on top of everything in the bar, centred on the fill.
///   - A bar that ends up past the edge of the screen is pushed back inside.
/// </summary>
[RequireComponent(typeof(Healthbar))]
[DefaultExecutionOrder(-10)]   // before HealthbarHealingEffect, so its glow picks up this frame's colour
public class CoopHealthbarStatus : MonoBehaviour
{
    private Healthbar bar;
    private CoopHealthbarLayout settings;
    private Image blackout;   // paints the empty bar black (the fill has no width at 0)
    private Text label;

    private Color from, to, shown;
    private float fade, blackAmount, enabledAt;
    private bool first = true;
    private bool warnedNoLayout, warnedOffScreen;

    private static readonly Dictionary<Sprite, Sprite> greys = new Dictionary<Sprite, Sprite>();
    private static readonly Vector3[] corners = new Vector3[4];

    private void Awake()
    {
        bar = GetComponent<Healthbar>();
    }

    private void OnEnable()
    {
        first = true;   // a bar coming back (respawn) starts on the right colour, with no fade
        enabledAt = Time.unscaledTime;
        Canvas.willRenderCanvases += KeepOnScreen;   // runs after every LateUpdate, so after the layout has placed the bar
    }

    private void OnDisable()
    {
        Canvas.willRenderCanvases -= KeepOnScreen;
    }

    private void LateUpdate()
    {
        Image fill = bar.FillImage;
        HealthComponent health = bar.Health;
        if (fill == null || health == null || health.MaxHealth <= 0f) return;

        if (settings == null) settings = FindLayout();
        if (settings == null)
        {
            if (!warnedNoLayout && Time.unscaledTime > enabledAt + 2f)
            {
                warnedNoLayout = true;
                Debug.LogWarning("CoopHealthbarStatus: no CoopHealthbarLayout in the scene, so there is no health text or colour.", this);
            }
            return;
        }

        if (label == null) Build(fill);

        float current = Mathf.Clamp(health.CurrentHealth, 0f, health.MaxHealth);
        float percent = current / health.MaxHealth * 100f;

        UpdateColor(fill, percent, current <= 0f);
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
        if (!label.enabled || fill.canvas == null) return;

        // Round up, so a player with a sliver of health never reads 0.
        string percentText = Mathf.CeilToInt(percent - 0.001f) + "%";
        string amountText = Mathf.CeilToInt(current - 0.001f) + " / " + Mathf.CeilToInt(max - 0.001f);

        label.text = showPercent && showAmount ? percentText + "  (" + amountText + ")"
                   : showPercent ? percentText
                   : amountText;

        // Size the text in normal HUD units, however the bar itself has been scaled.
        RectTransform fr = fill.rectTransform;
        Rect rect = fr.rect;
        float unit = fill.canvas.rootCanvas.scaleFactor;
        Vector3 fillScale = fr.lossyScale;
        Vector3 parentScale = label.transform.parent.lossyScale;
        float px = Mathf.Abs(parentScale.x), py = Mathf.Abs(parentScale.y);
        if (unit <= 0f || px <= 0f || py <= 0f) return;

        float width = rect.width * Mathf.Abs(fillScale.x) / unit;
        float height = rect.height * Mathf.Abs(fillScale.y) / unit;

        RectTransform rt = label.rectTransform;
        rt.localScale = new Vector3(unit / px, unit / py, 1f);
        rt.sizeDelta = new Vector2(width, height);
        rt.position = fr.TransformPoint(rect.center);
        rt.rotation = fr.rotation;
        rt.SetAsLastSibling();

        label.fontSize = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(width, height) * settings.healthTextSize), 14, 120);
    }

    private void KeepOnScreen()
    {
        Image fill = bar.FillImage;
        if (fill == null || fill.canvas == null || fill.canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) return;

        fill.rectTransform.GetWorldCorners(corners);   // screen pixels on an Overlay canvas
        Vector2 min = corners[0], max = corners[0];
        for (int i = 1; i < 4; i++)
        {
            min = Vector2.Min(min, corners[i]);
            max = Vector2.Max(max, corners[i]);
        }

        Vector3 move = new Vector3(Push(min.x, max.x, Screen.width), Push(min.y, max.y, Screen.height), 0f);
        if (move == Vector3.zero) return;

        bar.transform.position += move;

        if (!warnedOffScreen)
        {
            warnedOffScreen = true;
            Debug.LogWarning("CoopHealthbarStatus: '" + name + "' was off screen (x " + min.x + " to " + max.x + ", y " + min.y + " to " + max.y +
                             ", screen " + Screen.width + " x " + Screen.height + ") and was pushed back by " + (Vector2)move + ".", this);
        }
    }

    // How far to move along one axis to get inside the screen. A bar longer than the screen is left alone.
    private static float Push(float low, float high, float size)
    {
        if (high - low > size) return 0f;
        if (low < 0f) return -low;
        return high > size ? size - high : 0f;
    }

    private void Build(Image fill)
    {
        fill.sprite = Grey(fill.sprite);   // black and white first, then the colour goes on top

        blackout = NewChild<Image>("HealthEmptyBlack", fill.rectTransform);
        RectTransform br = blackout.rectTransform;
        br.anchorMin = Vector2.zero;
        br.anchorMax = Vector2.one;
        br.offsetMin = br.offsetMax = Vector2.zero;
        blackout.sprite = fill.sprite;
        blackout.type = fill.sprite != null && fill.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        blackout.enabled = false;

        // Above everything in the bar: a frame drawn after the fill would hide text that sat inside the fill.
        Transform top = fill.canvas != null && fill.canvas.transform.IsChildOf(transform) ? fill.canvas.transform : transform;
        label = NewChild<Text>("HealthText", top);
        label.font = settings.healthTextFont != null ? settings.healthTextFont : BuiltInFont();
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.color = Color.white;

        Outline outline = label.gameObject.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(1.5f, -1.5f);
    }

    private static T NewChild<T>(string childName, Transform parent) where T : Graphic
    {
        GameObject go = new GameObject(childName, typeof(RectTransform), typeof(LayoutElement), typeof(T));
        go.layer = parent.gameObject.layer;
        go.GetComponent<LayoutElement>().ignoreLayout = true;   // never rearranges the bar
        go.transform.SetParent(parent, false);

        T graphic = go.GetComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    // A black and white copy of the bar art. The brightest part becomes pure white, so tints show at full strength.
    private static Sprite Grey(Sprite source)
    {
        if (source == null || greys.ContainsValue(source)) return source;

        Sprite made;
        if (greys.TryGetValue(source, out made) && made != null) return made;

        try
        {
            Texture2D sheet = source.texture;
            Rect r = source.packed ? source.textureRect : source.rect;

            // Copy through a RenderTexture, so the art does not need Read/Write turned on.
            RenderTexture temp = RenderTexture.GetTemporary(sheet.width, sheet.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(sheet, temp);
            RenderTexture.active = temp;
            Texture2D copy = new Texture2D(sheet.width, sheet.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, sheet.width, sheet.height), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(temp);

            int w = (int)r.width, h = (int)r.height;
            Color[] pixels = copy.GetPixels((int)r.x, (int)r.y, w, h);
            Destroy(copy);

            float peak = 0f;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a > 0.1f) peak = Mathf.Max(peak, pixels[i].maxColorComponent);
            }

            for (int i = 0; i < pixels.Length; i++)
            {
                float v = peak > 0f ? Mathf.Clamp01(pixels[i].maxColorComponent / peak) : 1f;
                pixels[i] = new Color(v, v, v, pixels[i].a);
            }

            Texture2D grey = new Texture2D(w, h, TextureFormat.RGBA32, false);
            grey.filterMode = sheet.filterMode;
            grey.wrapMode = TextureWrapMode.Clamp;
            grey.SetPixels(pixels);
            grey.Apply();

            Vector2 pivot = new Vector2(source.pivot.x / source.rect.width, source.pivot.y / source.rect.height);
            made = Sprite.Create(grey, new Rect(0, 0, w, h), pivot, source.pixelsPerUnit, 0, SpriteMeshType.FullRect, source.border);
            made.name = source.name + " (grey)";
            greys[source] = made;
            return made;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("CoopHealthbarStatus: could not make '" + source.name + "' black and white (" + e.Message + ").");
            return source;
        }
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
