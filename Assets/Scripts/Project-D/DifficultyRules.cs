using UnityEngine;

/// <summary>
/// THE DIFFICULTY RULES. One static place every script can read, same idea as CoopRules and PvpMode.
///
///                  damage taken                score     battery TICK (HealthDrain)              revive    one dies
///                  (everything except the tick)          speed         damage per tick
///     Easy         x 0.5                       x 0.5     x 1   (as set up)   x 1   (as set up)   yes       the other keeps playing
///     Medium       x 1                         x 1       x 1.5 (faster)      x 1                 yes       the other keeps playing   ("Medium" is FoeController.Difficulty.Normal)
///     Hard         x 2                         x 2       x 2.5 (rapid)       x 1                 no        BOTH die
///     Hard DANGER  x 4                         x 2       x 2.5 (rapid)       x 4                 no        BOTH die      (3 minutes of play into a room: the robot turns red)
///
/// "Damage taken" is every hit the players take: lava heat, water, spikes, traps (arrows, lasers...), the Polarity Shift hazards, and foe
/// contact damage. The battery tick (HealthDrain) is NOT scaled by it: the tick gets harder by ticking FASTER (Medium, Hard) and, in danger
/// mode only, by hitting 4x harder.
///
/// The difficulty itself is still FoeController.CurrentDifficulty (foes already read it), so there is only ONE number. This script adds:
///
///   Active          the difficulty that is really in force right now: PVP always counts as Easy, whatever is set, so players fight each
///                   other instead of dying to puzzles. Read this (not FoeController.CurrentDifficulty) for anything the rules above touch.
///   Remembered      the last difficulty picked under PLAY on the main menu (Medium if nothing was picked yet). Level Select runs on it.
///                   PVP never changes it: go into PVP and back out and Level Select still has your last difficulty.
///
///   DamageScale     0.5 / 1 / 2 for Active (and 4 while Hard's danger mode is on). Multiply EVERY hit a player takes by it, except the
///                   battery tick. FloorManager (lava, water, spikes), TrapDamage (all traps) and FoeController (contact damage) already do.
///   TrapDamageScale the same number as DamageScale. The old name, kept because FloorManager and the Polarity Shift hazards (electric floor,
///                   arrow traps) already read it, so there is ONE damage multiplier for the whole game.
///   TickRateScale   1 / 1.5 / 2.5 for Active: how much FASTER the battery tick (HealthDrain) ticks.
///   TickDamageScale 1 on every difficulty, 4 while Hard's danger mode is on: what each tick's damage is multiplied by.
///   ScoreScale      0.5 / 1 / 2 for Active (Polarity Shift's score multiplier).
///   CoresNeeded(n)  how many of a room's n cores it takes to open the exit hatch, and to earn a P rank: Easy 1, Medium 3, Hard all of them
///                   (never more than the room has). PVP: none.
///   CoresRequired   every difficulty. PVP: cores are optional.
///   HatchStartsUnlocked  PVP only.
///   DangerMode      Hard only: switched on by the DANGER COUNTDOWN three minutes (DangerDelaySeconds) of play into a room. Damage goes to 4x,
///                   the tick hits 4x, and every robot glows red (PlayerHazardFx draws it).
///   StartDangerTimer()  THE ROOM CALLS THIS when it begins (a new room, or the same room started over). It starts the countdown from 0.
///                   After that the countdown looks after itself (see DangerTimer): it starts over when the team goes into a different room
///                   (floor change), when the floor is restarted (Retry), and when any player dies; it waits while the Scanner Lens is HELD
///                   (the stage freeze), the pause menu / notebook / stairs menu / game-over screen is up; it never counts on Easy or Medium.
///   StopDangerTimer()   the room is over: removes the countdown and puts danger out.
///   DangerSecondsElapsed / DangerSecondsLeft   the countdown, for a HUD.
///   DangerChanged   raised when SetDanger flips danger on or off (PlayerHazardFx listens, to put the red glow on the players).
///   LinkedDeath     true on Hard: when one player dies the rest die too. CoopHealth does it.
///   CanRevive       false on Hard and in PVP. CoopDowned asks before it lets anybody save a downed player.
///
/// Who sets it:
///   MainMenuController   PLAY -> Easy / Normal / Hard calls Choose.  LEVEL SELECT calls UseForLevelSelect.  PVP calls UseForPvp.
///   PvpMode.Changed      keeps FoeController.CurrentDifficulty in step by itself (Easy while PVP is on, Remembered when it goes off), so a
///                        stage that flips PvpMode from somewhere else (StageLauncher) can't leave the wrong difficulty behind.
///
/// The memory lives for the play session (it survives scene loads and is reset when the game starts), like PvpMode.
/// </summary>
public static class DifficultyRules
{
    // Damage taken (every source except the battery tick). The "Trap" names are the old ones; other scripts may read them.
    public const float EasyTrapScale = 0.5f;
    public const float NormalTrapScale = 1f;
    public const float HardTrapScale = 2f;

    /// <summary>Hard difficulty, danger mode: damage multiplier (and the tick's damage multiplier).</summary>
    public const float DangerTrapScale = 4f;

    // Battery tick speed: how many times faster HealthDrain ticks than the interval it was set up with.
    public const float EasyTickRate = 1f;
    public const float NormalTickRate = 1.5f;
    public const float HardTickRate = 2.5f;

    /// <summary>Hard difficulty, danger mode: what each battery tick's damage is multiplied by. (Outside danger mode it is 1 on every difficulty.)</summary>
    public const float DangerTickDamageScale = 4f;

    // Cores it takes to open the exit hatch and to earn a P rank. Hard has no number: it takes every core in the room.
    public const int EasyCoresNeeded = 1;
    public const int NormalCoresNeeded = 3;

    /// <summary>Hard difficulty: seconds in a room before danger mode switches on.</summary>
    public const float DangerDelaySeconds = 180f;

    private static bool _danger;

    private static bool _hasChosen;
    private static FoeController.Difficulty _chosen = FoeController.Difficulty.Normal;

    /// <summary>Raised when SetDanger really changes danger mode (true = switched on, false = switched off). Not raised when it is set to what it already was.</summary>
    public static event System.Action<bool> DangerChanged;

    /// <summary>True once a difficulty was picked under PLAY this session.</summary>
    public static bool HasChosen { get { return _hasChosen; } }

    /// <summary>The last difficulty picked under PLAY, or Medium (Normal) if none was picked yet. PVP never changes it.</summary>
    public static FoeController.Difficulty Remembered
    {
        get { return _hasChosen ? _chosen : FoeController.Difficulty.Normal; }
    }

    /// <summary>The difficulty in force right now. PVP counts as Easy whatever FoeController.CurrentDifficulty says.</summary>
    public static FoeController.Difficulty Active
    {
        get { return PvpMode.Enabled ? FoeController.Difficulty.Easy : FoeController.CurrentDifficulty; }
    }

    /// <summary>What EVERY hit a player takes is multiplied by (lava, water, spikes, traps, foes): 0.5 Easy, 1 Medium, 2 Hard, 4 in Hard's danger mode.
    /// The battery tick is the one exception: it uses TickRateScale and TickDamageScale instead.</summary>
    public static float DamageScale
    {
        get
        {
            if (DangerMode) return DangerTrapScale;

            switch (Active)
            {
                case FoeController.Difficulty.Easy: return EasyTrapScale;
                case FoeController.Difficulty.Hard: return HardTrapScale;
                default: return NormalTrapScale;
            }
        }
    }

    /// <summary>The same number as DamageScale (the old name: lava, water, spikes and the traps were the first things to read it).</summary>
    public static float TrapDamageScale
    {
        get { return DamageScale; }
    }

    /// <summary>How much faster the battery tick (HealthDrain) ticks: 1 Easy (as set up), 1.5 Medium, 2.5 Hard. A tick that was every 1 s comes every 0.67 s on Medium and every 0.4 s on Hard.</summary>
    public static float TickRateScale
    {
        get
        {
            switch (Active)
            {
                case FoeController.Difficulty.Easy: return EasyTickRate;
                case FoeController.Difficulty.Hard: return HardTickRate;
                default: return NormalTickRate;
            }
        }
    }

    /// <summary>What each battery tick's damage is multiplied by: 1 on every difficulty, 4 while Hard's danger mode is on.</summary>
    public static float TickDamageScale
    {
        get { return DangerMode ? DangerTickDamageScale : 1f; }
    }

    /// <summary>True while Hard's danger mode is on. Only ever true on Hard; it is switched on by PolarityRoom and cleared at the start of every room attempt.</summary>
    public static bool DangerMode
    {
        get { return _danger && Active == FoeController.Difficulty.Hard; }
    }

    // ------------------------------------------------------------ the danger countdown (DangerTimer does the counting)

    /// <summary>A room begins: start the danger countdown from 0 (and put danger out if it was on). Call it once at the start of every room and
    /// every time a room is started over. Everything else (floor change, Retry, a death, the lens, pausing) the countdown handles by itself.</summary>
    public static void StartDangerTimer()
    {
        DangerTimer.Begin();
    }

    /// <summary>The room is over: removes the countdown and puts danger mode out.</summary>
    public static void StopDangerTimer()
    {
        DangerTimer.End();
    }

    /// <summary>True while a countdown exists for this room.</summary>
    public static bool DangerTimerRunning
    {
        get { return DangerTimer.IsRunning; }
    }

    /// <summary>Seconds of real play counted so far in this room attempt (waits while the game is held; 0 if there is no countdown or the difficulty is not Hard).</summary>
    public static float DangerSecondsElapsed
    {
        get { return DangerTimer.Elapsed; }
    }

    /// <summary>Seconds until danger mode switches on (0 once it is on). DangerDelaySeconds when no countdown is running.</summary>
    public static float DangerSecondsLeft
    {
        get { return Mathf.Max(0f, DangerDelaySeconds - DangerTimer.Elapsed); }
    }

    /// <summary>Switches danger mode on or off by hand. The countdown calls this itself (on at DangerDelaySeconds, off whenever it starts over), so a room
    /// does not need to. Only does anything on Hard (DangerMode is never true on another difficulty).</summary>
    public static void SetDanger(bool on)
    {
        if (_danger == on) return;

        _danger = on;
        if (DangerChanged != null) DangerChanged(on);
    }

    /// <summary>Score multiplier: 0.5 Easy, 1 Normal, 2 Hard.</summary>
    public static float ScoreScale
    {
        get
        {
            switch (Active)
            {
                case FoeController.Difficulty.Easy: return 0.5f;
                case FoeController.Difficulty.Hard: return 2f;
                default: return 1f;
            }
        }
    }

    /// <summary>How many cores this difficulty asks for in a room that has coresInRoom of them: Easy 1, Medium 3, Hard all.
    /// Never more than the room has, so a room with 2 cores asks for 2 on Medium. Ignores PVP (see CoresNeeded).</summary>
    public static int CoresNeededFor(FoeController.Difficulty difficulty, int coresInRoom)
    {
        if (coresInRoom <= 0) return 0;

        switch (difficulty)
        {
            case FoeController.Difficulty.Easy: return Mathf.Min(EasyCoresNeeded, coresInRoom);
            case FoeController.Difficulty.Hard: return coresInRoom;
            default: return Mathf.Min(NormalCoresNeeded, coresInRoom);
        }
    }

    /// <summary>How many cores are needed right now to open the exit hatch and to earn a P rank. 0 in PVP.
    /// The hatch opens when the cores taken are at or over this number.</summary>
    public static int CoresNeeded(int coresInRoom)
    {
        return PvpMode.Enabled ? 0 : CoresNeededFor(Active, coresInRoom);
    }

    /// <summary>The exit hatch needs cores on every difficulty (CoresNeeded says how many). PVP: cores are optional.</summary>
    public static bool CoresRequired
    {
        get { return !PvpMode.Enabled; }
    }

    /// <summary>PVP: exit hatches start unlocked.</summary>
    public static bool HatchStartsUnlocked
    {
        get { return PvpMode.Enabled; }
    }

    /// <summary>Hard: when one player dies, every other player that counts dies with them. Never in PVP.</summary>
    public static bool LinkedDeath
    {
        get { return Active == FoeController.Difficulty.Hard; }
    }

    /// <summary>Easy and Medium: a downed player can be revived. Not on Hard (they both die) and not in PVP (nobody is revived there).</summary>
    public static bool CanRevive
    {
        get { return !PvpMode.Enabled && Active != FoeController.Difficulty.Hard; }
    }

    // ------------------------------------------------------------ set by the main menu

    /// <summary>PLAY on the main menu: this difficulty runs now, and Level Select will use it later.</summary>
    public static void Choose(FoeController.Difficulty difficulty)
    {
        _chosen = difficulty;
        _hasChosen = true;
        FoeController.CurrentDifficulty = difficulty;
    }

    /// <summary>LEVEL SELECT: the last difficulty picked under PLAY, or Medium if there is none. Does not count as a pick.</summary>
    public static void UseForLevelSelect()
    {
        FoeController.CurrentDifficulty = Remembered;
    }

    /// <summary>PVP: Easy for the match. The remembered difficulty is left alone.</summary>
    public static void UseForPvp()
    {
        FoeController.CurrentDifficulty = FoeController.Difficulty.Easy;
    }

    // ------------------------------------------------------------ keeping FoeController in step with PVP

    private static void OnPvpChanged(bool on)
    {
        FoeController.CurrentDifficulty = on ? FoeController.Difficulty.Easy : Remembered;
    }

    // BeforeSceneLoad runs after every SubsystemRegistration reset, so PvpMode.ResetStatics (which clears its Changed event) can't wipe this.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ResetStatics()
    {
        _hasChosen = false;
        _chosen = FoeController.Difficulty.Normal;
        _danger = false;

        PvpMode.Changed -= OnPvpChanged;
        PvpMode.Changed += OnPvpChanged;
    }
}
