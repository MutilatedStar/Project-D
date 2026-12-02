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
/// </summary>
public class PolarityHud : MonoBehaviour
{
    public static PolarityHud Instance { get; private set; }

    private TextMeshProUGUI roomText, objectiveText, polarityText, coresText, statusText, toastText, hintText;
    private Image polarityChip, cooldownFill;
    private float toastUntil;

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
        Canvas canvas = StageUi.CreateCanvas("Polarity HUD Canvas", 120);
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

    private void Update()
    {
        PolarityRoom room = PolarityRoom.Current;
        if (room == null) return;

        roomText.text = "ROOM " + room.RoomNumber + " / " + PolarityRun.RoomCount + "   -   " + room.RoomName.ToUpperInvariant();
        objectiveText.text = room.Objective;

        MagneticPulse pulse = MagneticPulse.Instance;
        if (pulse != null)
        {
            Color c = PolarityColors.For(pulse.Polarity);
            polarityChip.color = c;
            polarityText.text = pulse.Polarity == PolarityMode.Attract ? "ATTRACT" : "REPEL";
            cooldownFill.rectTransform.anchorMax = new Vector2(1f - pulse.CooldownFraction, 1f);
            cooldownFill.color = pulse.CooldownFraction > 0f ? new Color(c.r, c.g, c.b, 0.55f) : c;
        }

        int need = room.RequiredCores;
        string coreLine = "CORES  " + PolarityRun.RoomCores + " / " + room.CoreCount;
        if (room.CoreCount > 0) coreLine += DifficultyRules.CoresRequired ? "   (needed to unlock the hatch)" : "   (optional)";
        coresText.text = coreLine;
        coresText.color = (need > 0 && PolarityRun.RoomCores < need) ? StageUi.Text : StageUi.Green;

        string diff = DifficultyRules.Active == FoeController.Difficulty.Easy ? "EASY" : DifficultyRules.Active == FoeController.Difficulty.Hard ? "HARD" : "NORMAL";
        string status = diff + "   -   RUN SCORE " + (PolarityRun.RunScore + CoopScore.Earned(1)) + "   -   TIME " + Format(PolarityRun.RoomSeconds);
        if (DifficultyRules.Active == FoeController.Difficulty.Hard)
        {
            if (DifficultyRules.DangerMode) status += "   -   DANGER MODE: 4x DAMAGE";
            else status += "   -   DANGER MODE IN " + Format(Mathf.Max(0f, DifficultyRules.DangerDelaySeconds - PolarityRun.RoomSeconds));
        }
        statusText.text = status;
        statusText.color = DifficultyRules.DangerMode ? StageUi.Red : StageUi.TextDim;

        hintText.gameObject.SetActive(PolarityOptions.ShowHints);

        bool showToast = Time.unscaledTime < toastUntil;
        toastText.gameObject.SetActive(showToast);
    }

    private static string Format(float seconds)
    {
        int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return (s / 60) + ":" + (s % 60).ToString("00");
    }
}
