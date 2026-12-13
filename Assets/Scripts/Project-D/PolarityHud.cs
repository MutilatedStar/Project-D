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
/// Health stays on the existing health bar. Each block of text sits on its own soft plate, so it reads over walls and floor.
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

    // ---- layout, in canvas units (1920 x 1080 reference). Change these to move things.
    private const float Edge = 24f;               // gap from the screen edge; matches the tool bar
    private const float Pad = 16f;                // space inside a plate
    private const float TopWidth = 680f;          // room name + objective; the objective wraps inside this
    private const float HintY = 8f;               // the key hints are the lowest row...
    private const float CoresY = 50f;             // ...and the cores / score plate sits above them, so they can never cross
    private const float CoresHeight = 96f;
    private const float ToastY = 196f;            // below the top-left plate

    private const float BottomBlockTop = CoresY + CoresHeight + 10f;   // the tool bar starts here
    private float topBlockBottom = 160f;                               // the health bar starts here (grows with a long objective)

    private const string PlaceholderLabel = "New Text";

    private Canvas canvas;
    private TextMeshProUGUI roomText, objectiveText, polarityText, coresText, statusText, toastText, hintText;
    private Image polarityChip, cooldownFill;
    private Image roomPlate, coresPlate, toastPlate, hintPlate;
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
        Instance.toastPlate.gameObject.SetActive(true);
        Instance.toastText.text = message;
        float width = Mathf.Min(Instance.toastText.preferredWidth + 2f, 1400f);
        Instance.toastText.rectTransform.sizeDelta = new Vector2(width, 60f);
        Instance.toastPlate.rectTransform.sizeDelta = new Vector2(width + Pad * 2f, 64f);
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

        Vector2 topLeft = new Vector2(0f, 1f), topRight = new Vector2(1f, 1f), bottomLeft = new Vector2(0f, 0f);

        // top left
        roomPlate = Plate("Top Left", root, topLeft, new Vector2(TopWidth, 130f), new Vector2(Edge, -Edge));
        roomText = StageUi.Label("Room", roomPlate.transform, "", 34f, StageUi.Text, TextAlignmentOptions.TopLeft, FontStyles.Bold);
        roomText.enableAutoSizing = true;   // a long room name shrinks instead of being cut off
        roomText.fontSizeMin = 22f;
        roomText.fontSizeMax = 34f;
        Place(roomText.rectTransform, topLeft, new Vector2(TopWidth - Pad * 2f, 44f), new Vector2(Pad, -12f));
        objectiveText = StageUi.Label("Objective", roomPlate.transform, "", 22f, StageUi.TextDim, TextAlignmentOptions.TopLeft);
        objectiveText.overflowMode = TextOverflowModes.Overflow;
        Place(objectiveText.rectTransform, topLeft, new Vector2(TopWidth - Pad * 2f, 60f), new Vector2(Pad, -58f));

        // top right: polarity chip + cooldown bar
        polarityChip = StageUi.Img("Polarity Chip", root, PolarityColors.Attract, StageUi.Rounded, true);
        Place(polarityChip.rectTransform, topRight, new Vector2(250f, 56f), new Vector2(-Edge, -Edge));
        polarityText = StageUi.Label("Polarity", polarityChip.transform, "ATTRACT", 32f, new Color(0.03f, 0.05f, 0.08f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
        StageUi.Stretch(polarityText.rectTransform);

        Image barBack = StageUi.Img("Pulse Bar", root, new Color(0f, 0f, 0f, 0.55f), StageUi.Rounded, true);
        barBack.pixelsPerUnitMultiplier = 3f;   // smaller corners: the full 20 px radius squashes a 14 px bar into an oval
        Place(barBack.rectTransform, topRight, new Vector2(250f, 14f), new Vector2(-Edge, -Edge - 64f));
        cooldownFill = StageUi.Img("Pulse Fill", barBack.transform, PolarityColors.Attract, StageUi.Rounded, true);
        cooldownFill.pixelsPerUnitMultiplier = 3f;
        StageUi.Stretch(cooldownFill.rectTransform);

        // bottom left
        coresPlate = Plate("Bottom Left", root, bottomLeft, new Vector2(600f, CoresHeight), new Vector2(Edge, CoresY));
        coresText = StageUi.Label("Cores", coresPlate.transform, "", 30f, StageUi.Text, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
        Place(coresText.rectTransform, bottomLeft, new Vector2(568f, 40f), new Vector2(Pad, 46f));
        statusText = StageUi.Label("Status", coresPlate.transform, "", 22f, StageUi.TextDim, TextAlignmentOptions.BottomLeft);
        Place(statusText.rectTransform, bottomLeft, new Vector2(568f, 34f), new Vector2(Pad, 10f));

        // centre top toast (hidden until there is a message)
        toastPlate = StageUi.Img("Toast Plate", root, StageUi.SoftBlack, StageUi.Rounded, true);
        StageUi.Top(toastPlate.rectTransform, new Vector2(700f, 64f), ToastY);
        toastText = StageUi.Label("Toast", toastPlate.transform, "", 40f, StageUi.Text, TextAlignmentOptions.Center, FontStyles.Bold);
        StageUi.Center(toastText.rectTransform, new Vector2(668f, 60f), Vector2.zero);
        toastPlate.gameObject.SetActive(false);

        // keys hint
        hintPlate = StageUi.Img("Key Hints", root, StageUi.SoftBlack, StageUi.Rounded, true);
        hintPlate.pixelsPerUnitMultiplier = 1.5f;
        hintText = StageUi.Label("Keys", hintPlate.transform, "Z / LEFT CLICK  pulse      X / RIGHT CLICK  switch polarity      BACKSPACE  restart room", 20f, StageUi.TextDim, TextAlignmentOptions.Center);
        float hintWidth = hintText.preferredWidth + 2f;
        StageUi.Bottom(hintPlate.rectTransform, new Vector2(hintWidth + Pad * 2f, 34f), HintY);
        StageUi.Center(hintText.rectTransform, new Vector2(hintWidth, 30f), Vector2.zero);
    }

    private static Image Plate(string name, Transform parent, Vector2 corner, Vector2 size, Vector2 offset)
    {
        Image plate = StageUi.Img(name, parent, StageUi.SoftBlack, StageUi.Rounded, true);
        Place(plate.rectTransform, corner, size, offset);
        return plate;
    }

    // The top plate is as tall as the objective needs.
    private void FitTopPlate()
    {
        float width = TopWidth - Pad * 2f;
        float height = string.IsNullOrEmpty(objectiveText.text) ? 0f : objectiveText.GetPreferredValues(objectiveText.text, width, 0f).y;
        objectiveText.rectTransform.sizeDelta = new Vector2(width, height);
        float plate = 58f + height + 12f;
        roomPlate.rectTransform.sizeDelta = new Vector2(TopWidth, plate);

        float bottom = Mathf.Max(160f, Edge + plate + 10f);
        if (Mathf.Approximately(bottom, topBlockBottom)) return;
        topBlockBottom = bottom;
        appliedScale = -1f;   // move the health bar
    }

    // The bottom plate is as wide as its longer line.
    private void FitCoresPlate()
    {
        float width = Mathf.Max(coresText.preferredWidth, statusText.preferredWidth) + 2f;
        coresText.rectTransform.sizeDelta = new Vector2(width, 40f);
        statusText.rectTransform.sizeDelta = new Vector2(width, 34f);
        coresPlate.rectTransform.sizeDelta = new Vector2(width + Pad * 2f, CoresHeight);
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
            layout.margin = new Vector2(layout.margin.x, topBlockBottom * scale);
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
            FitTopPlate();
        }

        KeepBarsClear();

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

        hintPlate.gameObject.SetActive(PolarityOptions.ShowHints);

        bool showToast = Time.unscaledTime < toastUntil;
        toastPlate.gameObject.SetActive(showToast);
    }

    private void UpdateCoresLine(PolarityRoom room)
    {
        int taken = PolarityRun.RoomCores;
        int total = room.CoreCount;
        int need = DifficultyRules.CoresNeeded(total);   // the same number that opens the hatch
        bool required = DifficultyRules.CoresRequired;

        if (taken != shownCores || total != shownCoreTotal || need != shownNeed || required != shownRequired)
        {
            shownCores = taken;
            shownCoreTotal = total;
            shownNeed = need;
            shownRequired = required;

            string coreLine = "CORES  " + taken + " / " + (required ? need : total);
            if (total > 0 && !required) coreLine += "   (optional)";
            else if (total > 0)
            {
                coreLine += taken >= need ? "   HATCH OPEN" : "   HATCH LOCKED";
                if (total > need) coreLine += "   <size=70%>(" + total + " in room)</size>";
            }
            coresText.text = coreLine;
            FitCoresPlate();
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
        FitCoresPlate();
        statusText.color = dangerMode ? StageUi.Red : StageUi.TextDim;
    }

    private static string Format(float seconds)
    {
        int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return (s / 60) + ":" + (s % 60).ToString("00");
    }
}
