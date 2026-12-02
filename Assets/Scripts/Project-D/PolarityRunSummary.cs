using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The run summary shown after the last room (Reactor Core). Built in code. The room-by-room rank screen is the existing LevelResults panel, which has already
/// been shown for the final room by the time this appears; this adds the run totals (rooms cleared, cores, score, difficulty) and the way out.
/// </summary>
public static class PolarityRunSummary
{
    public static void Show(MonoBehaviour runner)
    {
        if (runner == null) return;

        Canvas canvas = StageUi.CreateCanvas("Polarity Run Summary", 950);
        StageUi.EnsureEventSystem();

        Image dim = StageUi.Img("Dim", canvas.transform, new Color(0f, 0f, 0f, 0.82f));
        StageUi.Stretch(dim.rectTransform);

        Image card = StageUi.Img("Card", canvas.transform, StageUi.Panel, StageUi.Rounded, true);
        StageUi.Center(card.rectTransform, new Vector2(1000f, 720f), Vector2.zero);

        TextMeshProUGUI title = StageUi.Label("Title", card.transform, "REACTOR STABILISED", 64f, StageUi.Green, TextAlignmentOptions.Center, FontStyles.Bold);
        StageUi.Top(title.rectTransform, new Vector2(940f, 90f), 36f);
        TextMeshProUGUI sub = StageUi.Label("Sub", card.transform, "RUN COMPLETE", 28f, StageUi.TextDim, TextAlignmentOptions.Center, FontStyles.Bold);
        StageUi.Top(sub.rectTransform, new Vector2(940f, 40f), 128f);

        string diff = DifficultyRules.Active == FoeController.Difficulty.Easy ? "EASY" : DifficultyRules.Active == FoeController.Difficulty.Hard ? "HARD" : "NORMAL";
        string body = "ROOMS CLEARED     " + PolarityRun.RoomsCleared + " / " + PolarityRun.RoomCount + "\n" +
                      "ENERGY CORES      " + PolarityRun.RunCores + "\n" +
                      "RUN SCORE         " + PolarityRun.RunScore + "\n" +
                      "DIFFICULTY        " + diff;
        TextMeshProUGUI stats = StageUi.Label("Stats", card.transform, body, 38f, StageUi.Text, TextAlignmentOptions.Center, FontStyles.Bold);
        stats.lineSpacing = 18f;
        StageUi.Top(stats.rectTransform, new Vector2(900f, 300f), 200f);

        MakeButton(card.transform, "STAGE SELECT", StageUi.Violet, -200f, delegate { Leave(runner, "LevelSelect", "Level Select"); });
        MakeButton(card.transform, "MAIN MENU", StageUi.Blue, 200f, delegate { Leave(runner, "Mainmenu", "MainMenu", "Main Menu"); });

        Time.timeScale = 1f;
    }

    private static void MakeButton(Transform parent, string text, Color accent, float x, UnityEngine.Events.UnityAction onClick)
    {
        Image bg;
        Button b = StageUi.MakeButton(text, parent, StageUi.Card, StageUi.CardHot, out bg);
        StageUi.Bottom(bg.rectTransform, new Vector2(340f, 84f), 50f);
        bg.rectTransform.anchoredPosition = new Vector2(x, 50f);
        TextMeshProUGUI label = StageUi.Label("Label", bg.transform, text, 34f, accent, TextAlignmentOptions.Center, FontStyles.Bold);
        StageUi.Stretch(label.rectTransform);
        b.onClick.AddListener(onClick);
    }

    private static void Leave(MonoBehaviour runner, params string[] sceneNames)
    {
        string scene = StageUi.ResolveScene(sceneNames);
        if (scene == null)
        {
            Debug.LogWarning("PolarityRunSummary: none of the scenes " + string.Join(", ", sceneNames) + " is in Build Settings.");
            return;
        }

        GameReset.ResetRun();
        PolarityRun.ResetRun();
        StageSelection.Clear();
        if (sceneNames[0] == "LevelSelect")
        {
            DifficultyRules.UseForLevelSelect();
            StageSelection.RequestBrowse(StageMode.Puzzle);
        }
        StageUi.FadeAndLoad(runner, scene);
    }
}
