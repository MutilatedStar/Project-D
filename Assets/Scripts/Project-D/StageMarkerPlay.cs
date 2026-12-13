// StageMarkerPlay.cs - Project D "Polarity Shift"
// Makes the Stage Definition markers WORK: energy cores, pressure plates, doors, the exit hatch and the core readout.
// Stage Marker Art draws them; this decides what state they are in. It is added to every Puzzle stage automatically.
// Source: written with Claude (Anthropic) for Project D.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Ilumisoft.HealthSystem;

/// <summary>
/// CORES    walk over one to take it: +5% health (EnergyCore.HealFraction). It is counted in PolarityRun, so the score and results screens see it.
/// HATCH    DifficultyRules.CoresNeeded decides: Easy 1 core, Medium 3, Hard all (never more than the stage has). PVP: open.
/// DOORS    with a Polarity Room, the room keeps blocking and opening them. Without one, this does (crates press the plates).
/// EXIT     with a Polarity Room: room.CompleteRoom() (score, results, next room). Without one: LevelResults.Complete, the SAME results screen
///          (time, cores, score, rank, then RETRY / MAIN MENU / NEXT LEVEL). Only when the ranks are switched off does the old clear banner run.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(StageDefinition))]
[AddComponentMenu("Stages/Stage Marker Play")]
public class StageMarkerPlay : MonoBehaviour
{
    [Tooltip("How close (in tiles) the robot's centre must be to take a core.")]
    [Range(0.2f, 1f)] public float pickupRadius = 0.55f;
    [Tooltip("Show CORES x / y and the hatch state at the bottom of the screen. Only on stages with no Polarity Room (those already have a HUD).")]
    public bool showReadout = true;
    [Tooltip("Only used when the results screen is switched off (Rank Settings > Enabled) and the stage has no Polarity Room: where the clear banner sends you. The results screen's Main Menu button uses Rank Settings > Main Menu Scene.")]
    public string menuScene = "Mainmenu";

    private StageDefinition stage;
    private StageMarkerArt art;
    private PolarityRoom room;

    private readonly HashSet<Transform> taken = new HashSet<Transform>();
    private readonly List<List<BoxCollider2D>> doorWalls = new List<List<BoxCollider2D>>();
    private bool[] latched;
    private int total;
    private float tile = 1f;
    private bool ready, cleared;

    private Canvas hud;
    private TextMeshProUGUI readout;
    private string note;
    private float noteUntil, nextSweep;

    /// <summary>True once this stage is being played and its markers can decide the hatch.
    /// A Polarity Room stage with no core markers is left to the room, so its own core count is never wiped.</summary>
    public bool HandlesHatch { get { return ready && stage.exitHatch != null && (total > 0 || room == null); } }

    private int Needed { get { return DifficultyRules.CoresNeeded(total); } }
    public bool HatchUnlocked { get { return DifficultyRules.HatchStartsUnlocked || taken.Count >= Needed; } }

    private IEnumerator Start()
    {
        stage = GetComponent<StageDefinition>();

        float waited = 0f;
        while (waited < 4f && CoopHealth.Players.Count == 0)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return new WaitForSecondsRealtime(0.25f);   // StageLauncher moves the players to the spawns first
        if (!IsBeingPlayed()) yield break;

        art = GetComponent<StageMarkerArt>();
        room = GetComponent<PolarityRoom>();
        tile = StageMarkerArt.MeasureTile(this, art != null ? art.tileSizeOverride : 0f);

        total = 0;
        for (int i = 0; i < stage.cores.Count; i++) if (stage.cores[i] != null) total++;
        latched = new bool[stage.doors.Count];

        if (room == null)
        {
            PolarityRun.BeginRoom();
            BuildDoorWalls();
            BuildEnergyCores();
        }
        DifficultyRules.StartDangerTimer();   // only counts on Hard
        if (showReadout && total > 0 && room == null) BuildReadout();
        ready = true;
    }

    // The stage the menu picked. Pressing Play straight in the scene: the puzzle stage whose start is nearest the robot.
    private bool IsBeingPlayed()
    {
        if (StageLauncher.Current != null) return StageLauncher.Current == stage;

        CoopHealth player = PolarityPlayer.Current;
        if (player == null) return false;

        Vector2 at = PolarityPlayer.Center(player);
        StageDefinition best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < StageDefinition.All.Count; i++)
        {
            StageDefinition s = StageDefinition.All[i];
            if (s == null || s.mode != StageMode.Puzzle) continue;
            float d = Vector2.Distance(s.SpawnFor(1), at);
            if (d < bestDistance) { bestDistance = d; best = s; }
        }
        return best == stage;
    }

    private void Update()
    {
        if (!ready) return;

        bool blocked = PolarityInput.Blocked;   // paused, results or Lights Out screen
        if (hud != null) hud.enabled = !blocked;
        if (blocked || cleared) return;

        UpdateCores();
        UpdateDoors();
        UpdateHatch();
        UpdateReadout();

        if (Time.unscaledTime >= nextSweep)
        {
            nextSweep = Time.unscaledTime + 1f;
            HidePlaceholders();
        }
    }

    // This script's count is the truth, so a second core system can never double count or lose one.
    private void LateUpdate()
    {
        if (!ready || cleared || total == 0 || PolarityRun.RoomCores == taken.Count) return;

        PolarityRun.AbandonAttempt();
        for (int i = 0; i < taken.Count; i++) PolarityRun.AddCore();
    }

    private void UpdateCores()
    {
        for (int i = 0; i < stage.cores.Count; i++)
        {
            Transform core = stage.cores[i];
            if (core == null || taken.Contains(core)) continue;

            CoopHealth taker = PlayerWithin(core.position, pickupRadius * tile);
            if (taker == null) continue;

            taken.Add(core);

            // Exactly one 5% heal per core. Every marker normally has a real Energy Core (PolarityRoom or BuildEnergyCores built it), and that core
            // does the heal (Take is safe even if it already collected itself this frame). Only a marker with no Energy Core on it is healed here.
            EnergyCore built = EnergyCore.At(core.position, 0.45f * tile);
            if (built != null) built.Take(taker);
            else EnergyCore.Heal(taker);

            if (art != null) art.SetCoreCollected(i, true);
            core.gameObject.SetActive(false);
            Say(HatchUnlocked ? "CORE COLLECTED - HATCH OPEN" : "CORE COLLECTED");
        }
    }

    private void UpdateDoors()
    {
        for (int d = 0; d < stage.doors.Count && d < latched.Length; d++)
        {
            StageDoor door = stage.doors[d];
            if (door == null) continue;

            int count = 0;
            bool every = true;
            for (int p = 0; p < door.plates.Count; p++)
            {
                Transform plate = door.plates[p];
                if (plate == null) continue;

                bool pressed = StageMarkerArt.HeldByCrate(plate.position, 0.4f * tile);
                if (art != null) art.SetPlatePressed(d, count, pressed);
                if (!pressed) every = false;
                count++;
            }

            bool open = count > 0 && every;
            if (door.latchOpen) open = latched[d] = latched[d] || open;
            if (art != null) art.SetDoorOpen(d, open);

            if (d >= doorWalls.Count) continue;
            for (int b = 0; b < doorWalls[d].Count; b++)
            {
                BoxCollider2D wall = doorWalls[d][b];
                CoopHealth player = PolarityPlayer.Current;
                Collider2D body = player != null ? player.GetComponentInChildren<Collider2D>() : null;
                if (body != null) wall.gameObject.layer = body.gameObject.layer;   // follow the robot's floor level
                wall.enabled = !open;
            }
        }
    }

    // With no Polarity Room nothing builds the energy cores, so they are built here the way PolarityRoom does it: a real Energy Core on every
    // marker. That is what makes a core heal 5%, score its points and show up in the results screen (LevelResults counts Energy Cores).
    private void BuildEnergyCores()
    {
        for (int i = 0; i < stage.cores.Count; i++)
        {
            Transform marker = stage.cores[i];
            if (marker == null) continue;

            GameObject go = new GameObject("Energy Core");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(marker.position.x, marker.position.y, 0f);
            go.AddComponent<EnergyCore>();
        }

        LevelResults.NotifyCollectablesReset();   // the results screen counted this room's cores a moment ago, before these existed
    }

    private void BuildDoorWalls()
    {
        for (int d = 0; d < stage.doors.Count; d++)
        {
            List<BoxCollider2D> walls = new List<BoxCollider2D>();
            StageDoor door = stage.doors[d];
            for (int b = 0; door != null && b < door.doorBlocks.Count; b++)
            {
                if (door.doorBlocks[b] == null) continue;
                GameObject go = new GameObject("Door Wall");
                go.transform.SetParent(transform, false);
                go.transform.position = door.doorBlocks[b].position;
                BoxCollider2D box = go.AddComponent<BoxCollider2D>();
                box.size = new Vector2(tile, tile);
                walls.Add(box);
            }
            doorWalls.Add(walls);
        }
    }

    private void UpdateHatch()
    {
        bool open = HatchUnlocked;
        if (art != null) art.SetHatchUnlocked(open);
        if (!HandlesHatch || !AnyPlayerWithin(stage.exitHatch.position, stage.exitHatchRadius)) return;

        if (!open)
        {
            int missing = Needed - taken.Count;
            string locked = "HATCH LOCKED - " + missing + (missing == 1 ? " MORE CORE" : " MORE CORES");
            if (room != null && Time.unscaledTime >= noteUntil) PolarityHud.Toast(locked);   // once every 2 seconds
            if (room == null || Time.unscaledTime >= noteUntil) Say(locked);
            return;
        }

        cleared = true;
        if (hud != null) hud.enabled = false;
        if (room != null)
        {
            if (!room.Completing) room.CompleteRoom();
        }
        else
        {
            DifficultyRules.StopDangerTimer();

            // The same results screen the Polarity Room stages use: time, cores, score and rank, saved as this stage's best, then
            // RETRY / MAIN MENU / NEXT LEVEL. It returns false when the ranks are switched off (or in a PVP arena): then the old banner runs.
            // (Outside Level Select, with no stage picked, the screen has one button and calls the banner when it is pressed.)
            if (!LevelResults.Complete(() => StartCoroutine(ClearStage()))) StartCoroutine(ClearStage());
        }
    }

    private IEnumerator ClearStage()
    {
        StageBanner.Show(this, "Stage Clear", "CORES " + taken.Count + " / " + total, StageUi.Teal, 2f);
        yield return new WaitForSecondsRealtime(3f);

        string scene = StageUi.ResolveScene(menuScene, "MainMenu");
        if (scene != null) StageUi.FadeAndLoad(this, scene);
        else Debug.LogWarning("Stage Marker Play: scene '" + menuScene + "' is not in Build Settings.", this);
    }

    /// <summary>The first living player whose centre is within radius of the point, or null.</summary>
    private static CoopHealth PlayerWithin(Vector2 at, float radius)
    {
        for (int i = 0; i < CoopHealth.Players.Count; i++)
        {
            CoopHealth p = CoopHealth.Players[i];
            if (p != null && p.IsAlive && Vector2.Distance(PolarityPlayer.Center(p), at) <= radius) return p;
        }
        return null;
    }

    private static bool AnyPlayerWithin(Vector2 at, float radius)
    {
        return PlayerWithin(at, radius) != null;
    }

    // ------------------------------------------------------------ readout

    private void BuildReadout()
    {
        hud = StageUi.CreateCanvas("Core Readout", 500);
        Image plate = StageUi.Img("Plate", hud.transform, StageUi.SoftBlack, StageUi.Rounded, true);
        StageUi.Bottom(plate.rectTransform, new Vector2(820f, 64f), 24f);
        readout = StageUi.Label("Text", plate.transform, "", 30f, StageUi.Text, TextAlignmentOptions.Center, FontStyles.Bold);
        StageUi.Stretch(readout.rectTransform);
    }

    private void Say(string text)
    {
        note = text;
        noteUntil = Time.unscaledTime + 2f;
    }

    private void UpdateReadout()
    {
        if (readout == null) return;

        bool open = HatchUnlocked;
        readout.color = open ? StageUi.Teal : StageUi.Text;
        readout.text = Time.unscaledTime < noteUntil
            ? note
            : "CORES " + taken.Count + " / " + Needed + "    HATCH " + (open ? "OPEN" : "LOCKED");
    }

    // ------------------------------------------------------------ plain shapes drawn by other scripts

    // Hides the code-made squares / circles / rings sitting on a marker that already shows real art, so they can't cover it.
    private void HidePlaceholders()
    {
        if (art == null) return;

        List<Transform> markers = new List<Transform>(stage.cores);
        markers.Add(stage.exitHatch);
        for (int d = 0; d < stage.doors.Count; d++)
        {
            if (stage.doors[d] == null) continue;
            markers.AddRange(stage.doors[d].doorBlocks);
            markers.AddRange(stage.doors[d].plates);
        }

        SpriteRenderer[] all = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            SpriteRenderer r = all[i];
            Sprite s = r.sprite;
            if (s == null || (s != PolarityArt.Square && s != PolarityArt.Circle && s != PolarityArt.Ring)) continue;

            int o = r.sortingOrder;
            if (o != PolarityArt.OrderPlate && o != PolarityArt.OrderPad && o != PolarityArt.OrderPad + 1
                && o != PolarityArt.OrderDoor && o != PolarityArt.OrderItem) continue;
            if (r.bounds.size.x > tile * 1.2f || r.bounds.size.y > tile * 1.2f) continue;   // not a floor or backdrop

            for (int m = 0; m < markers.Count; m++)
            {
                if (markers[m] == null || !art.HasRealArt(markers[m])) continue;
                if (Vector2.Distance(r.transform.position, markers[m].position) > 0.45f * tile) continue;
                r.enabled = false;
                break;
            }
        }
    }

    private void OnDestroy()
    {
        if (hud != null) Destroy(hud.gameObject);
    }
}
