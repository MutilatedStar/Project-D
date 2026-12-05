using UnityEngine;
using Ilumisoft.HealthSystem;

/// <summary>
/// THE DANGER COUNTDOWN: three minutes (DifficultyRules.DangerDelaySeconds) of real play on Hard, then DifficultyRules.SetDanger(true) turns
/// danger mode on (4x damage, 4x tick, red robots). You never add this by hand: DifficultyRules.StartDangerTimer() makes it.
///
/// WHEN A ROOM BEGINS (a new room, or the same room started over) the room calls  DifficultyRules.StartDangerTimer()  once. From then on
/// everything below is automatic:
///
///   IT STARTS OVER, AND THE RED GLOW GOES, when
///     - the team goes into a different room: FloorController.FloorChanged (a new floor), or StartDangerTimer() again (a room inside a stage)
///     - the floor is started over: FloorManager.OnFloorRestarted (Retry after the game-over screen)
///     - ANY player that counts dies (a hit, the tick, a pit, the lava): checked every frame, so it can't be missed
///     - the scene is left: this object lives in the scene, so it goes with it (and danger is cleared as it goes)
///
///   IT WAITS (the clock stands still, nothing is lost) while the game is not really running:
///     - the SCANNER LENS is held (the stage freezes: GameFreeze.IsFrozen, and Time.timeScale is 0)
///     - the pause menu, the notebook, the stairs menu or a floor change is up (TrapBase.Paused, the same switch the traps wait on)
///     - the Lights Out screen or the rank screen is up
///     - Time.timeScale is 0 for any other reason
///     A TAP on the lens does not pause it (the stage keeps running, so does the clock): only HOLDING the lens freezes the stage.
///
///   IT DOES NOTHING on Easy and Medium: the clock stays at 0 there, and only Hard ever gets danger.
///
/// Danger that is already on stays on while the lens is held (the red glow just stands still with everything else). It only goes off
/// when the clock starts over (the list above).
///
/// For testing: select the "DangerTimer" object while playing. "Seconds" is the clock and "Last Reset" says why it last started over.
/// </summary>
[DisallowMultipleComponent]
public class DangerTimer : MonoBehaviour
{
    private static DangerTimer instance;

    [Header("Read only (watch it while playing)")]
    [Tooltip("Seconds of real play counted since the clock last started over. Danger mode switches on at DifficultyRules.DangerDelaySeconds.")]
    [SerializeField] private float seconds;
    [Tooltip("Why the clock last started over.")]
    [SerializeField] private string lastReset = "room started";
    [Tooltip("True while the clock is standing still (a menu, the lens, the game-over screen...) or while the difficulty is not Hard.")]
    [SerializeField] private bool waiting;

    private bool anyoneDown;   // was somebody that counts down on the last frame (so one death is noticed once)

    // ------------------------------------------------------------ what DifficultyRules calls

    /// <summary>True while a countdown exists in the scene (StartDangerTimer was called and the room has not been left or stopped).</summary>
    public static bool IsRunning { get { return instance != null; } }

    /// <summary>Seconds of real play counted so far (0 when there is no countdown).</summary>
    public static float Elapsed { get { return instance != null ? instance.seconds : 0f; } }

    /// <summary>A room begins: start counting from 0 (and put danger mode out if it was on). Calling it again just starts over.</summary>
    public static void Begin()
    {
        if (instance == null)
        {
            GameObject go = new GameObject("DangerTimer");
            instance = go.AddComponent<DangerTimer>();
        }
        instance.StartOver("room started");
    }

    /// <summary>The room is over (or there is no room any more): remove the countdown and put danger mode out.</summary>
    public static void End()
    {
        if (instance == null) return;

        DangerTimer old = instance;
        instance = null;
        Destroy(old.gameObject);
        DifficultyRules.SetDanger(false);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    // ------------------------------------------------------------ setup

    private void OnEnable()
    {
        FloorController.FloorChanged += HandleFloorChanged;
        FloorManager.OnFloorRestarted += HandleFloorRestarted;
    }

    private void OnDisable()
    {
        FloorController.FloorChanged -= HandleFloorChanged;
        FloorManager.OnFloorRestarted -= HandleFloorRestarted;
    }

    private void OnDestroy()
    {
        // The scene is gone (or End was called): danger must not carry over into whatever comes next.
        if (instance == this)
        {
            instance = null;
            DifficultyRules.SetDanger(false);
        }
    }

    private void HandleFloorChanged(int floor)
    {
        StartOver("different room (floor " + floor + ")");
    }

    private void HandleFloorRestarted()
    {
        StartOver("floor started over");
    }

    // The clock goes back to 0 and danger mode goes out. The countdown itself keeps existing: it counts again as soon as the game runs.
    private void StartOver(string why)
    {
        seconds = 0f;
        lastReset = why;
        DifficultyRules.SetDanger(false);
    }

    // ------------------------------------------------------------ running

    private void Update()
    {
        if (instance != this) return;   // End() was called this frame

        // A death is checked FIRST and always, even while the game is held (the frame the Lights Out screen starts).
        if (SomebodyJustDied()) StartOver("a player died");

        if (DifficultyRules.Active != FoeController.Difficulty.Hard)
        {
            seconds = 0f;   // only Hard has danger: Easy and Medium never count
            waiting = true;
            return;
        }

        waiting = GameIsHeld();
        if (waiting) return;

        seconds += Time.deltaTime;
        if (seconds >= DifficultyRules.DangerDelaySeconds) DifficultyRules.SetDanger(true);   // does nothing if it is already on
    }

    // True while the game is not really running. The lens freeze sets Time.timeScale to 0 and FoeController.Frozen (GameFreeze does both, and
    // IsFrozen is true while it holds), so it is caught here three ways: the clock stops even if the lens is set not to touch the time scale.
    private static bool GameIsHeld()
    {
        return Time.timeScale <= 0f
            || GameFreeze.IsFrozen            // the Scanner Lens is held
            || FoeController.IsPaused         // the notebook, the pause menu, anything that froze the foes by hand
            || TrapBase.Paused                // stairs menu, a floor change, the pause menu, the Lights Out screen
            || LevelResults.IsActive;         // the rank screen
    }

    // True on the frame a player that counts goes from alive to down. (On Hard one death kills everybody, so the first one is the one that counts.)
    private bool SomebodyJustDied()
    {
        bool down = false;
        for (int n = 1; n <= TrapPlayers.MaxPlayers && !down; n++)
        {
            CoopHealth p = CoopHealth.Get(n);
            if (p != null && CoopRules.Counts(p.PlayerNumber) && !p.IsAlive) down = true;
        }

        bool died = down && !anyoneDown;
        anyoneDown = down;
        return died;
    }
}
