using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Polarity Shift HUD, built in code on its own canvas (nothing to set up; PolarityRoom creates it). It adds what the existing health bar and score
/// panel do not show:
///     top left      the current room and its objective
///     top right     the current polarity (colour + word) and the pulse cooldown
///     bottom left   cores collected / needed, difficulty, run score, and on Hard the danger-mode countdown
///     centre top    short messages (core collected, hatch locked...)
///     bottom        the three keys
/// Health stays on the existing health bar.
///
/// NO OVERLAPS: the health bar and the tool bar are placed by the Coop HUD layouts (CoopHealthbarLayout / CoopInventoryLayout, Auto Snap puts them in
/// a corner at "Margin" pixels). This HUD owns the text blocks in those same corners, so it moves their margins to clear its own text:
///     the health bar sits BELOW the room name and objective (top left),
///     the tool bar sits ABOVE the cores / difficulty / score lines (bottom left).
/// The margins are in screen pixels, so they follow the canvas scale and are only rewritten when it changes. Layouts in Free mode are left alone.
/// A health bar label that still says the TextMeshPro default ("New Text") is blanked: nothing was ever writing into it.
/// </summary>
public class PolarityHud : MonoBehaviour
{
    public static PolarityHud Instance { get; private set; }

    // Canvas units (1920 x 1080 reference) taken up by the code-built text blocks in Build(): the top-left block ends here, the bottom-left block starts here.
    private const float TopBlockBottom = 160f;
    private const float BottomBlockTop = 126f;

    private const string PlaceholderLabel = "New Text";

    private Canvas canvas;
    private TextMeshProUGUI roomText, objectiveText, polarityText, coresText, statusText, toastText, hintText;
    private Image polarityChip, cooldownFill;
    private float toastUntil;

    private CoopHealthbarLayout[] healthLayouts;
    private CoopInventoryLayout[] toolbarLayouts;
    private float appliedScale = -1f;

    // What the text was last built from, so a string is only rebuilt when something in it changed (no per-frame string garbage).
    private PolarityRoom shownRoom;
    private string shownObjective;
    private int shownCores = -1, shownCoreTotal = -1, shownNeed = -1;
    private bool shownRequired;
    private int shownDifficulty = -1, shownScore = int.MinValue, shownSeconds = -1, shownDanger = -2;
    private bool shownDangerMode;

    public static void EnsureExists()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("Polarity HUD");
        go.AddComponent<PolarityHud>();
    }

    public static void Toast(string message)
    {
        if (Instance == null) return;
        Instance.toastText.text = message;
        Instance.toastUntil = Time.unscaledTime + 2.2f;
    }

    private void Awake()
    {
        Instance = this;
        Build();
        FindLayouts();
        BlankPlaceholderLabels();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private static void Place(RectTransform rt, Vector2 anchor, Vector2 size, Vector2 offset)
    {
        rt.anchorMin = anchor; rt.anchorMax = anchor; rt.pivot = anchor;
        rt.sizeDelta = size; rt.anchoredPosition = offset;
    }

    private void Build()
    {
        canvas = StageUi.CreateCanvas("Polarity HUD Canvas", 120);
        canvas.transform.SetParent(transform, false);
        Transform root = canvas.transform;

        // top left
        roomText = StageUi.Label("Room", root, "", 34f, StageUi.Text, TextAlignmentOptions.TopLeft, FontStyles.Bold);
        Place(roomText.rectTransform, new Vector2(0f, 1f), new Vector2(900f, 44f), new Vector2(36f, -28f));
        objectiveText = StageUi.Label("Objective", root, "", 22f, StageUi.TextDim, TextAlignmentOptions.TopLeft);
        objectiveText.overflowMode = TextOverflowModes.Overflow;
        Place(objectiveText.rectTransform, new Vector2(0f, 1f), new Vector2(760f, 70f), new Vector2(36f, -74f));

        // top right: polarity chip + cooldown bar
        polarityChip = StageUi.Img("Polarity Chip", root, PolarityColors.Attract, StageUi.Rounded, true);
        Place(polarityChip.rectTransform, new Vector2(1f, 1f), new Vector2(250f, 56f), new Vector2(-36f, -28f));
        polarityText = StageUi.Label("Polarity", polarityChip.transform, "ATTRACT", 32f, new Color(0.03f, 0.05f, 0.08f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
        StageUi.Stretch(polarityText.rectTransform);

        Image barBack = StageUi.Img("Pulse Bar", root, new Color(0f, 0f, 0f, 0.55f), StageUi.Rounded, true);
        Place(barBack.rectTransform, new Vector2(1f, 1f), new Vector2(250f, 14f), new Vector2(-36f, -92f));
        cooldownFill = StageUi.Img("Pulse Fill", barBack.transform, PolarityColors.Attract, StageUi.Rounded, true);
        cooldownFill.rectTransform.anchorMin = Vector2.zero;
        cooldownFill.rectTransform.anchorMax = Vector2.one;
        cooldownFill.rectTransform.offsetMin = Vector2.zero;
        cooldownFill.rectTransform.offsetMax = Vector2.zero;

        // bottom left
        coresText = StageUi.Label("Cores", root, "", 30f, StageUi.Text, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
        Place(coresText.rectTransform, new Vector2(0f, 0f), new Vector2(700f, 40f), new Vector2(36f, 74f));
        statusText = StageUi.Label("Status", root, "", 22f, StageUi.TextDim, TextAlignmentOptions.BottomLeft);
        Place(statusText.rectTransform, new Vector2(0f, 0f), new Vector2(900f, 34f), new Vector2(36f, 36f));

        // centre top toast
        toastText = StageUi.Label("Toast", root, "", 40f, StageUi.Text, TextAlignmentOptions.Center, FontStyles.Bold);
        StageUi.Top(toastText.rectTransform, new Vector2(1400f, 60f), 140f);

        // keys hint
        hintText = StageUi.Label("Keys", root, "Z / LEFT CLICK  pulse      X / RIGHT CLICK  switch polarity      BACKSPACE  restart room", 20f, StageUi.TextDim, TextAlignmentOptions.Center);
        StageUi.Bottom(hintText.rectTransform, new Vector2(1500f, 30f), 10f);
    }

    // ------------------------------------------------------------ keeping clear of the health bar and the tool bar

    // Found once, here: the layouts are scene objects, and a per-frame search would be wasted work.
    private void FindLayouts()
    {
        healthLayouts = FindObjectsByType<CoopHealthbarLayout>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        toolbarLayouts = FindObjectsByType<CoopInventoryLayout>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        appliedScale = -1f;
    }

    // Writes the margins again only when the canvas scale (screen size) has changed.
    private void KeepBarsClear()
    {
        float scale = canvas != null ? canvas.scaleFactor : 1f;
        if (scale <= 0f || Mathf.Approximately(scale, appliedScale)) return;
        appliedScale = scale;

        for (int i = 0; healthLayouts != null && i < healthLayouts.Length; i++)
        {
            CoopHealthbarLayout layout = healthLayouts[i];
            if (layout == null || layout.mode == CoopHudLayout.LayoutMode.Free) continue;
            layout.margin = new Vector2(layout.margin.x, TopBlockBottom * scale);
        }

        for (int i = 0; toolbarLayouts != null && i < toolbarLayouts.Length; i++)
        {
            CoopInventoryLayout layout = toolbarLayouts[i];
            if (layout == null || layout.mode == CoopHudLayout.LayoutMode.Free) continue;
            layout.margin = new Vector2(layout.margin.x, BottomBlockTop * scale);
        }
    }

    // A TextMeshPro object that still has its default text is a label nobody wrote into (the health bar's). If a script does write to it later,
    // that text simply shows; this only empties the placeholder.
    private static void BlankPlaceholderLabels()
    {
        TMP_Text[] all = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            TMP_Text label = all[i];
            if (label != null && label.gameObject.name == PlaceholderLabel && label.text == PlaceholderLabel) label.text = "";
        }
    }

    // ------------------------------------------------------------ every frame

    private void Update()
    {
        PolarityRoom room = PolarityRoom.Current;
        if (room == null) return;

        KeepBarsClear();

        if (room != shownRoom)
        {
            shownRoom = room;
            roomText.text = "ROOM " + room.RoomNumber + " / " + PolarityRun.RoomCount + "   -   " + room.RoomName.ToUpperInvariant();
        }

        string objective = room.Objective;
        if (objective != shownObjective)
        {
            shownObjective = objective;
            objectiveText.text = objective;
        }

        MagneticPulse pulse = MagneticPulse.Instance;
        if (pulse != null)
        {
            Color c = PolarityColors.For(pulse.Polarity);
            polarityChip.color = c;
            polarityText.text = pulse.Polarity == PolarityMode.Attract ? "ATTRACT" : "REPEL";
            cooldownFill.rectTransform.anchorMax = new Vector2(1f - pulse.CooldownFraction, 1f);
            cooldownFill.color = pulse.CooldownFraction > 0f ? new Color(c.r, c.g, c.b, 0.55f) : c;
        }

        UpdateCoresLine(room);
        UpdateStatusLine();

        hintText.gameObject.SetActive(PolarityOptions.ShowHints);

        bool showToast = Time.unscaledTime < toastUntil;
        toastText.gameObject.SetActive(showToast);
    }

    private void UpdateCoresLine(PolarityRoom room)
    {
        int need = room.RequiredCores;
        int taken = PolarityRun.RoomCores;
        int total = room.CoreCount;
        bool required = DifficultyRules.CoresRequired;

        if (taken != shownCores || total != shownCoreTotal || need != shownNeed || required != shownRequired)
        {
            shownCores = taken;
            shownCoreTotal = total;
            shownNeed = need;
            shownRequired = required;

            string coreLine = "CORES  " + taken + " / " + total;
            if (total > 0) coreLine += required ? "   (needed to unlock the hatch)" : "   (optional)";
            coresText.text = coreLine;
            coresText.color = (need > 0 && taken < need) ? StageUi.Text : StageUi.Green;
        }
    }

    private void UpdateStatusLine()
    {
        FoeController.Difficulty difficulty = DifficultyRules.Active;
        int diffIndex = difficulty == FoeController.Difficulty.Easy ? 0 : difficulty == FoeController.Difficulty.Hard ? 2 : 1;
        int score = PolarityRun.RunScore + CoopScore.Earned(1);
        int seconds = Mathf.Max(0, Mathf.FloorToInt(PolarityRun.RoomSeconds));
        bool dangerMode = DifficultyRules.DangerMode;
        int dangerLeft = -1;   // -1 = not shown (not Hard, or danger mode is already on)
        if (diffIndex == 2 && !dangerMode) dangerLeft = Mathf.Max(0, Mathf.FloorToInt(DifficultyRules.DangerDelaySeconds - PolarityRun.RoomSeconds));

        if (diffIndex == shownDifficulty && score == shownScore && seconds == shownSeconds && dangerMode == shownDangerMode && dangerLeft == shownDanger) return;
        shownDifficulty = diffIndex;
        shownScore = score;
        shownSeconds = seconds;
        shownDangerMode = dangerMode;
        shownDanger = dangerLeft;

        string diff = diffIndex == 0 ? "EASY" : diffIndex == 2 ? "HARD" : "NORMAL";
        string status = diff + "   -   RUN SCORE " + score + "   -   TIME " + Format(seconds);
        if (diffIndex == 2)
        {
            if (dangerMode) status += "   -   DANGER MODE: 4x DAMAGE";
            else status += "   -   DANGER MODE IN " + Format(dangerLeft);
        }
        statusText.text = status;
        statusText.color = dangerMode ? StageUi.Red : StageUi.TextDim;
    }

    private static string Format(float seconds)
    {
        int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return (s / 60) + ":" + (s % 60).ToString("00");
    }
}
