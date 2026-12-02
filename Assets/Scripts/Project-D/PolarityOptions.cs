using UnityEngine;

/// <summary>
/// The three options on the Options page, saved in PlayerPrefs (so they are remembered between runs):
///     VOLUME           master volume, steps 100 / 75 / 50 / 25 / 0 percent (AudioListener.volume)
///     FULLSCREEN       window or fullscreen
///     CONTROL HINTS    the line of key hints at the bottom of the in-game HUD
/// Apply() is called when the main menu opens and when a room starts, so the saved choices are always in force.
/// </summary>
public static class PolarityOptions
{
    private const string VolumeKey = "ps_volume";
    private const string FullscreenKey = "ps_fullscreen";
    private const string HintsKey = "ps_hints";

    private static readonly float[] VolumeSteps = { 1f, 0.75f, 0.5f, 0.25f, 0f };

    public static float Volume { get { return PlayerPrefs.GetFloat(VolumeKey, 1f); } }
    public static bool Fullscreen { get { return PlayerPrefs.HasKey(FullscreenKey) ? PlayerPrefs.GetInt(FullscreenKey) == 1 : Screen.fullScreen; } }
    public static bool ShowHints { get { return PlayerPrefs.GetInt(HintsKey, 1) == 1; } }

    public static string VolumeText { get { return Mathf.RoundToInt(Volume * 100f) + "%"; } }
    public static string FullscreenText { get { return Fullscreen ? "ON" : "OFF"; } }
    public static string HintsText { get { return ShowHints ? "ON" : "OFF"; } }

    public static void CycleVolume()
    {
        int next = 0;
        for (int i = 0; i < VolumeSteps.Length; i++)
        {
            if (Mathf.Abs(VolumeSteps[i] - Volume) < 0.01f) { next = (i + 1) % VolumeSteps.Length; break; }
        }
        PlayerPrefs.SetFloat(VolumeKey, VolumeSteps[next]);
        PlayerPrefs.Save();
        Apply();
    }

    public static void ToggleFullscreen()
    {
        PlayerPrefs.SetInt(FullscreenKey, Fullscreen ? 0 : 1);
        PlayerPrefs.Save();
        Apply();
    }

    public static void ToggleHints()
    {
        PlayerPrefs.SetInt(HintsKey, ShowHints ? 0 : 1);
        PlayerPrefs.Save();
    }

    public static void Apply()
    {
        AudioListener.volume = Volume;
        if (PlayerPrefs.HasKey(FullscreenKey)) Screen.fullScreen = PlayerPrefs.GetInt(FullscreenKey) == 1;
    }
}
