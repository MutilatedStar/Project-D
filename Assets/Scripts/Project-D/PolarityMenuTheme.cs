using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gives the Main Menu and Level Select scenes the same look as the Puzzle scene:
/// a dark research-station hull (the Pixel Sci-Fi floor and wall colors), hazard-amber
/// highlights (the same amber the pause menu and electric floor use), and teal / blue / coral
/// accents that stay the brightest things on screen.
///
/// The menu UI itself takes its colors from StageUi (Panel, Card, CardHot, Text...), which now
/// holds the station palette, so this component only adds what StageUi cannot:
///   1. Camera:   solid station-void background.
///   2. Backdrop: steel plating + vignette + hazard strips on a canvas BEHIND the menu canvas.
///   3. Recolor:  OFF by default. A safety net for UI that does NOT read StageUi (a color typed
///                straight into a controller): every Graphic is pushed through the station
///                palette, neutrals along a hull-to-ice ramp by brightness, saturated colors to
///                the nearest accent by hue. Do not leave it on for UI that already uses StageUi,
///                or those colors get mapped a second time and drift.
///
/// Add it to any scene with a menu (one empty GameObject). Untick "Add Backdrop" or "Theme
/// Camera" in the Inspector to turn a part off, or disable the component altogether.
/// </summary>
[DisallowMultipleComponent]
public class PolarityMenuTheme : MonoBehaviour
{
    [Header("What to apply")]
    public bool themeCamera = true;
    public bool addBackdrop = true;
    [Tooltip("Safety net only. Leave OFF while the menus take their colors from StageUi; switch ON if a panel or label still shows an old color.")]
    public bool recolorUi = false;

    [Header("Station palette (sampled from the Puzzle scene tiles)")]
    public Color voidColor = new Color32(14, 18, 27, 255);       // #0E121B  deepest shadow
    public Color hullDark = new Color32(26, 32, 46, 255);        // #1A202E  floor shadow
    public Color hullPanel = new Color32(42, 50, 66, 255);       // #2A3242  wall dark, buttons / plates
    public Color hullEdge = new Color32(64, 72, 92, 255);        // #40485C  floor
    public Color hullLight = new Color32(90, 102, 120, 255);     // #5A6678  wall
    public Color steelText = new Color32(154, 168, 192, 255);    // #9AA8C0  secondary text
    public Color iceWhite = new Color32(232, 238, 248, 255);     // #E8EEF8  primary text
    public Color amber = new Color32(242, 191, 64, 255);         // #F2BF40  hazard / selected
    public Color teal = new Color32(62, 230, 208, 255);          // #3EE6D0  core / terminal
    public Color attractBlue = new Color32(74, 144, 255, 255);   // #4A90FF  polarity blue
    public Color repelCoral = new Color32(255, 107, 107, 255);   // #FF6B6B  polarity red

    [Header("Backdrop")]
    public int backdropSortingOrder = -500;
    public Color backdropBase = new Color32(20, 26, 40, 255);    // #141A28
    [Min(1)] public int panelTexelScale = 4;
    public bool hazardStripes = true;
    [Range(0f, 1f)] public float hazardStripeAlpha = 0.55f;
    [Min(4)] public int stripeHeight = 14;
    public bool vignette = true;
    [Range(0f, 1f)] public float vignetteStrength = 0.85f;

    [Header("Recolor")]
    [Tooltip("Seconds between looks for newly created UI (it is also checked every frame at start-up).")]
    public float scanInterval = 0.1f;
    [Tooltip("Graphics whose name contains one of these are left alone (stage thumbnails, previews).")]
    public string[] skipNameContains = { "Thumb", "Preview", "Photo" };

    // ---------------------------------------------------------------- state

    const int PlateTexels = 64;
    static readonly float[] RampAt = { 0f, 0.10f, 0.18f, 0.30f, 0.45f, 0.75f, 1f };

    Color[] ramp;

    Transform backdropRoot;
    RectTransform backdropRect;
    RawImage plating;
    RawImage stripeTop;
    RawImage stripeBottom;
    Vector2 lastSize = new Vector2(-1f, -1f);
    readonly List<Texture2D> madeTextures = new List<Texture2D>();

    readonly HashSet<Graphic> known = new HashSet<Graphic>();
    readonly List<Graphic> tracked = new List<Graphic>();
    readonly Dictionary<Graphic, Color> applied = new Dictionary<Graphic, Color>();
    float nextScan;
    int frames;

    // ---------------------------------------------------------------- lifecycle

    void Awake()
    {
        ramp = new[] { voidColor, hullDark, hullPanel, hullEdge, hullLight, steelText, iceWhite };
    }

    void Start()
    {
        if (themeCamera) ApplyCamera();
        if (addBackdrop) BuildBackdrop();
    }

    void LateUpdate()
    {
        UpdateBackdropLayout();

        if (!recolorUi) return;

        float now = Time.unscaledTime;
        if (frames < 12 || now >= nextScan)
        {
            Rescan();
            nextScan = now + Mathf.Max(0.02f, scanInterval);
        }
        frames++;

        // Runs after the controllers' Update(), so animated colors (hover, selection, fades)
        // are re-mapped every frame. A graphic we already mapped and nobody touched is skipped,
        // which keeps the mapping from being applied twice.
        for (int i = tracked.Count - 1; i >= 0; i--)
        {
            Graphic g = tracked[i];
            if (g == null)
            {
                tracked.RemoveAt(i);
                continue;
            }

            Color current = g.color;
            Color last;
            if (applied.TryGetValue(g, out last) && current == last) continue;

            Color mapped = Remap(current);
            g.color = mapped;
            applied[g] = mapped;
        }
    }

    void OnDestroy()
    {
        for (int i = 0; i < madeTextures.Count; i++)
        {
            if (madeTextures[i] != null) Destroy(madeTextures[i]);
        }
        madeTextures.Clear();
    }

    // ---------------------------------------------------------------- camera

    void ApplyCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) cam = FindFirstObjectByType<Camera>();
        if (cam == null) return;

        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = voidColor;
    }

    // ---------------------------------------------------------------- recolor

    void Rescan()
    {
        Graphic[] all = FindObjectsByType<Graphic>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            Graphic g = all[i];
            if (!known.Add(g)) continue;
            if (ShouldSkip(g)) continue;
            tracked.Add(g);
        }
    }

    bool ShouldSkip(Graphic g)
    {
        if (backdropRoot != null && g.transform.IsChildOf(backdropRoot)) return true;

        // An untinted (pure white) sprite or texture is a picture, such as a stage thumbnail
        // or an icon, and should keep its own colors. A tinted one is a panel and gets themed.
        Image img = g as Image;
        if (img != null && img.sprite != null && IsPlainWhite(img.color)) return true;

        RawImage raw = g as RawImage;
        if (raw != null && raw.texture != null && IsPlainWhite(raw.color)) return true;

        if (skipNameContains != null)
        {
            string n = g.name;
            for (int i = 0; i < skipNameContains.Length; i++)
            {
                string s = skipNameContains[i];
                if (!string.IsNullOrEmpty(s) && n.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
        }

        return false;
    }

    static bool IsPlainWhite(Color c)
    {
        return c.r > 0.97f && c.g > 0.97f && c.b > 0.97f && c.a > 0.97f;
    }

    /// <summary>Old color in, station color out. Alpha is preserved.</summary>
    public Color Remap(Color c)
    {
        float h, s, v;
        Color.RGBToHSV(c, out h, out s, out v);

        Color o;
        if (s < 0.28f || v < 0.38f)
        {
            // Neutral or dark: backgrounds, plates, body text. Follow the hull-to-ice ramp.
            o = Ramp(v);
        }
        else
        {
            // Saturated and bright: an accent. Snap to the nearest station accent by hue and
            // fade it toward the plate color as it gets dimmer.
            float deg = h * 360f;
            Color accent;
            if (deg < 18f || deg >= 335f) accent = repelCoral;
            else if (deg < 70f) accent = amber;
            else if (deg < 175f) accent = teal;
            else accent = attractBlue;

            o = Color.Lerp(hullPanel, accent, Mathf.InverseLerp(0.35f, 0.85f, v));
        }

        o.a = c.a;
        return o;
    }

    Color Ramp(float v)
    {
        if (ramp == null) ramp = new[] { voidColor, hullDark, hullPanel, hullEdge, hullLight, steelText, iceWhite };

        v = Mathf.Clamp01(v);
        for (int i = 1; i < RampAt.Length; i++)
        {
            if (v <= RampAt[i])
            {
                return Color.Lerp(ramp[i - 1], ramp[i], Mathf.InverseLerp(RampAt[i - 1], RampAt[i], v));
            }
        }
        return ramp[ramp.Length - 1];
    }

    // ---------------------------------------------------------------- backdrop

    void BuildBackdrop()
    {
        GameObject root = new GameObject("Polarity Menu Backdrop", typeof(RectTransform));
        root.transform.SetParent(transform, false);
        backdropRoot = root.transform;
        backdropRect = root.GetComponent<RectTransform>();

        // No GraphicRaycaster on purpose, so this canvas never takes clicks from the menu.
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = backdropSortingOrder;

        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Solid base
        GameObject baseGo = new GameObject("Base", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        baseGo.transform.SetParent(backdropRoot, false);
        Image baseImage = baseGo.GetComponent<Image>();
        baseImage.color = backdropBase;
        baseImage.raycastTarget = false;
        Stretch(baseGo.GetComponent<RectTransform>());

        // Steel plating
        plating = AddRaw("Plating", MakePlatingTexture(), Color.white);
        Stretch(plating.rectTransform);

        // Vignette
        if (vignette)
        {
            RawImage vig = AddRaw("Vignette", MakeVignetteTexture(), Color.white);
            Stretch(vig.rectTransform);
        }

        // Hazard strips
        if (hazardStripes)
        {
            Texture2D hazard = MakeHazardTexture();

            stripeTop = AddRaw("Hazard Strip Top", hazard, Color.white);
            RectTransform t = stripeTop.rectTransform;
            t.anchorMin = new Vector2(0f, 1f);
            t.anchorMax = new Vector2(1f, 1f);
            t.pivot = new Vector2(0.5f, 1f);
            t.anchoredPosition = Vector2.zero;
            t.sizeDelta = new Vector2(0f, stripeHeight);

            stripeBottom = AddRaw("Hazard Strip Bottom", hazard, Color.white);
            RectTransform b = stripeBottom.rectTransform;
            b.anchorMin = new Vector2(0f, 0f);
            b.anchorMax = new Vector2(1f, 0f);
            b.pivot = new Vector2(0.5f, 0f);
            b.anchoredPosition = Vector2.zero;
            b.sizeDelta = new Vector2(0f, stripeHeight);
        }
    }

    void UpdateBackdropLayout()
    {
        if (backdropRect == null || plating == null) return;

        Rect r = backdropRect.rect;
        Vector2 size = new Vector2(r.width, r.height);
        if (size.x <= 0f || size.y <= 0f || size == lastSize) return;
        lastSize = size;

        // Keep texels square and the same size on every screen shape.
        float plate = PlateTexels * Mathf.Max(1, panelTexelScale);
        plating.uvRect = new Rect(0f, 0f, size.x / plate, size.y / plate);

        // One hazard tile is as tall as the strip, so the stripes stay at 45 degrees.
        Rect strip = new Rect(0f, 0f, size.x / Mathf.Max(4, stripeHeight), 1f);
        if (stripeTop != null) stripeTop.uvRect = strip;
        if (stripeBottom != null) stripeBottom.uvRect = strip;
    }

    RawImage AddRaw(string objName, Texture tex, Color tint)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        go.transform.SetParent(backdropRoot, false);
        RawImage raw = go.GetComponent<RawImage>();
        raw.texture = tex;
        raw.color = tint;
        raw.raycastTarget = false;
        return raw;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    // ---------------------------------------------------------------- generated textures

    Texture2D NewTexture(int w, int h, FilterMode filter, TextureWrapMode wrap)
    {
        Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.filterMode = filter;
        t.wrapMode = wrap;
        t.hideFlags = HideFlags.HideAndDontSave;
        madeTextures.Add(t);
        return t;
    }

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    // 64 x 64 tile = four 32 x 32 plates with seams, a lit top-left edge and corner rivets.
    Texture2D MakePlatingTexture()
    {
        const int N = PlateTexels;
        const int P = N / 2;

        Texture2D tex = NewTexture(N, N, FilterMode.Point, TextureWrapMode.Repeat);
        Color32[] px = new Color32[N * N];

        Color clear = new Color(0f, 0f, 0f, 0f);
        Color seam = WithAlpha(voidColor, 0.60f);
        Color lit = WithAlpha(hullEdge, 0.40f);
        Color wash = WithAlpha(hullPanel, 0.16f);
        Color rivet = WithAlpha(hullEdge, 0.70f);

        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                int lx = x % P;
                int ly = y % P;

                Color c = (((x / P) + (y / P)) % 2 == 0) ? wash : clear;

                if (lx == P - 1 || ly == P - 1) c = seam;
                else if (lx == 0 || ly == 0) c = lit;

                bool nearX = lx == 3 || lx == 4 || lx == P - 5 || lx == P - 4;
                bool nearY = ly == 3 || ly == 4 || ly == P - 5 || ly == P - 4;
                if (nearX && nearY) c = rivet;

                px[y * N + x] = c;
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);
        return tex;
    }

    // Clear in the middle, station void toward the corners.
    Texture2D MakeVignetteTexture()
    {
        const int N = 128;
        Texture2D tex = NewTexture(N, N, FilterMode.Bilinear, TextureWrapMode.Clamp);
        Color32[] px = new Color32[N * N];

        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                float dx = ((x + 0.5f) / N) * 2f - 1f;
                float dy = ((y + 0.5f) / N) * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.4142135f; // 0 centre .. 1 corner
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d)) * vignetteStrength;
                px[y * N + x] = WithAlpha(voidColor, a);
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);
        return tex;
    }

    // 16 x 16 diagonal amber / void stripes, like the hazard tile in the tileset.
    Texture2D MakeHazardTexture()
    {
        const int N = 16;
        Texture2D tex = NewTexture(N, N, FilterMode.Point, TextureWrapMode.Repeat);
        Color32[] px = new Color32[N * N];

        Color on = WithAlpha(amber, hazardStripeAlpha);
        Color off = WithAlpha(voidColor, hazardStripeAlpha);

        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                px[y * N + x] = ((x + y) % N) < (N / 2) ? on : off;
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);
        return tex;
    }
}
