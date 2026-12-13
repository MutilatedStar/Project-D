// StageMarkerPlay.cs - Project D "Polarity Shift"
// Makes the markers on a StageDefinition actually work while you play: the robot picks up energy cores, crates press the plates, doors
// block the way until their plates are held, and the exit hatch unlocks once the cores are in and clears the room when the robot reaches it.
// Source: written with Claude (Anthropic) for Project D. Uses the project's own CoopHealth, StageUi and StageBanner. The pictures are drawn by
// StageMarkerArt.cs.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using TMPro;
using Ilumisoft.HealthSystem;

/// <summary>
/// Put on the same object as a Stage Definition (Tools > Stages > Link Marker Art To Palette adds it, and the game adds it by itself to a
/// puzzle stage that has no Polarity Room). It only runs for the stage that is playing right now, so a scene full of stages is fine.
///
///   CORES    the robot's centre gets within Core Reach of a core marker: the core is picked up (the marker is switched off, so its picture goes
///            too) and the counter at the top of the screen goes up.
///   PLATES   a crate (any moving, non-trigger physics body that is not a robot) on a plate presses it. ALL plates of a door must be held at the
///            same moment to open it. A door set to latch stays open; otherwise it closes again when a plate comes up.
///   DOORS    every door block gets a solid collider (on the same physics layer as the room's walls, so the robot and the crates are stopped by
///            exactly what stops them at a wall). The collider is switched off while the door is open.
///   HATCH    locked until every core is in (untick Require All Cores for Easy). Unlocked and the robot's centre within the stage's Exit Hatch
///            Radius: "ROOM CLEAR", the RoomCleared event fires, and the scene named in Next Scene Name (if any) is loaded.
///
/// Retry that does not reload the scene? Call ResetRoom() from it to put the cores back and close the doors.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(StageDefinition))]
[AddComponentMenu("Stages/Stage Marker Play")]
public class StageMarkerPlay : MonoBehaviour
{
    /// <summary>Fires when a core is picked up: (cores collected, cores in the room). Hook your HUD here.</summary>
    public static event System.Action<int, int> CoresChanged;

    /// <summary>Fires once when the robot leaves through an unlocked hatch.</summary>
    public static event System.Action<StageDefinition> RoomCleared;

    [Header("Cores")]
    [Tooltip("How close (in tiles) the robot's centre must get to a core to pick it up.")]
    [Min(0.1f)] public float coreReach = 0.5f;
    [Tooltip("ON: the hatch stays locked until every core is picked up (Normal and Hard). OFF: the hatch is open from the start (Easy).")]
    public bool requireAllCores = true;
    [Tooltip("Show 'CORES 1 / 3' at the top of the screen.")]
    public bool showCoreCounter = true;

    [Header("Plates and doors")]
    [Tooltip("How close (in tiles) a crate must be to the middle of a plate to press it. Matches the yellow circle in the Scene view.")]
    [Min(0.1f)] public float plateReach = 0.4f;
    [Tooltip("For testing: the robot standing on a plate presses it too. Leave OFF for the real puzzle (only crates press plates).")]
    public bool robotPressesPlates = false;

    [Header("Leaving the room")]
    [Tooltip("Scene to fade to when the robot leaves through the hatch. Empty = only show the ROOM CLEAR banner and fire the RoomCleared event.")]
    public string nextSceneName = "";

    /// <summary>Cores picked up so far.</summary>
    public int CoresCollected { get { return collected; } }

    /// <summary>Cores in the room.</summary>
    public int CoresTotal { get { return total; } }

    /// <summary>True once every core is in (or none are needed).</summary>
    public bool HatchUnlocked { get { return hatchUnlocked; } }

    private const string ColliderName = "~Marker Play Door";

    private StageDefinition stage;
    private StageMarkerArt art;
    private float tile = 1f;

    private bool[] taken = new bool[0];
    private int collected;
    private int total;

    private readonly List<bool> doorOpen = new List<bool>();
    private readonly List<bool> doorLatched = new List<bool>();
    private readonly List<List<Collider2D>> doorColliders = new List<List<Collider2D>>();

    private bool hatchUnlocked;
    private bool roomCleared;
    private bool noteShown;

    private Canvas counterCanvas;
    private TextMeshProUGUI counterText;

    // ------------------------------------------------------------------ life cycle

    private void OnEnable()
    {
        stage = GetComponent<StageDefinition>();
        if (stage == null || stage.mode == StageMode.Pvp)
        {
            enabled = false;   // PVP arenas have no cores, plates or hatch
            return;
        }
        BuildState();
    }

    private void OnDisable()
    {
        RemoveDoorColliders();
        if (counterCanvas != null) Destroy(counterCanvas.gameObject);
        counterCanvas = null;
        counterText = null;
    }

    private void BuildState()
    {
        art = GetComponent<StageMarkerArt>();
        tile = StageMarkerArt.MeasureTile(this, art != null ? art.tileSizeOverride : 0f);

        // Cores.
        int count = stage.cores != null ? stage.cores.Count : 0;
        taken = new bool[count];
        collected = 0;
        total = 0;
        for (int i = 0; i < count; i++)
        {
            if (stage.cores[i] != null) total++;
        }

        // Doors: a solid collider on every block, closed to begin with.
        RemoveDoorColliders();
        int layer = WallLayer();
        int doors = stage.doors != null ? stage.doors.Count : 0;
        for (int d = 0; d < doors; d++)
        {
            doorOpen.Add(false);
            doorLatched.Add(false);

            List<Collider2D> colliders = new List<Collider2D>();
            StageDoor door = stage.doors[d];
            if (door != null)
            {
                for (int b = 0; b < door.doorBlocks.Count; b++)
                {
                    Transform block = door.doorBlocks[b];
                    if (block == null) continue;
                    colliders.Add(MakeDoorCollider(block, layer));
                }
            }
            doorColliders.Add(colliders);
        }

        hatchUnlocked = !requireAllCores || total == 0;
        roomCleared = false;

        if (GetComponent("PolarityRoom") != null && !noteShown)
        {
            noteShown = true;
            Debug.Log("Stage Marker Play on '" + name + "': this stage also has a Polarity Room. If the Polarity Room already makes the cores, "
                    + "plates, doors and hatch work, untick Stage Marker Play so they are not handled twice.", this);
        }
    }

    // The same physics layer as the room's wall tilemap, so whatever the walls stop, the door stops too.
    private int WallLayer()
    {
        Tilemap[] maps = GetComponentsInChildren<Tilemap>(true);
        for (int i = 0; i < maps.Length; i++)
        {
            if (maps[i].gameObject.name.ToLowerInvariant().Contains("wall")) return maps[i].gameObject.layer;
        }

        Tilemap[] all = FindObjectsByType<Tilemap>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].gameObject.name.ToLowerInvariant().Contains("wall")) return all[i].gameObject.layer;
        }
        return gameObject.layer;
    }

    private Collider2D MakeDoorCollider(Transform block, int layer)
    {
        GameObject go = new GameObject(ColliderName);
        go.layer = layer;

        Transform t = go.transform;
        t.SetParent(block, false);
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;

        Vector3 scale = block.lossyScale;
        BoxCollider2D box = go.AddComponent<BoxCollider2D>();
        box.size = new Vector2(tile / Mathf.Max(Mathf.Abs(scale.x), 0.0001f), tile / Mathf.Max(Mathf.Abs(scale.y), 0.0001f));
        return box;
    }

    private void RemoveDoorColliders()
    {
        for (int d = 0; d < doorColliders.Count; d++)
        {
            for (int c = 0; c < doorColliders[d].Count; c++)
            {
                if (doorColliders[d][c] != null) Destroy(doorColliders[d][c].gameObject);
            }
        }
        doorColliders.Clear();
        doorOpen.Clear();
        doorLatched.Clear();
    }

    // ------------------------------------------------------------------ every frame

    private void Update()
    {
        if (stage == null) return;

        CoopHealth[] players = CoopHealth.Players.ToArray();

        if (!IsRunningStage(players))
        {
            if (counterCanvas != null) counterCanvas.gameObject.SetActive(false);
            return;
        }

        UpdateCores(players);
        UpdateDoors(players);
        UpdateHatch(players);
        UpdateCounter();
    }

    // The stage the launcher started. With no launcher choice (Play pressed right in the scene), the stage nearest to the first robot.
    private bool IsRunningStage(CoopHealth[] players)
    {
        if (StageLauncher.Current != null) return StageLauncher.Current == stage;

        if (players.Length == 0 || players[0] == null) return StageDefinition.All.Count <= 1;

        Vector3 at = players[0].transform.position;
        StageDefinition nearest = null;
        float best = float.MaxValue;
        for (int i = 0; i < StageDefinition.All.Count; i++)
        {
            StageDefinition s = StageDefinition.All[i];
            if (s == null || s.mode == StageMode.Pvp) continue;
            float d = (s.transform.position - at).sqrMagnitude;
            if (d < best) { best = d; nearest = s; }
        }
        return nearest == stage;
    }

    private void UpdateCores(CoopHealth[] players)
    {
        float reach = coreReach * tile;
        for (int i = 0; i < taken.Length; i++)
        {
            Transform core = stage.cores[i];
            if (core == null || taken[i]) continue;

            for (int p = 0; p < players.Length; p++)
            {
                if (players[p] == null) continue;
                if (Vector2.Distance(players[p].transform.position, core.position) > reach) continue;

                taken[i] = true;
                collected++;
                core.gameObject.SetActive(false);   // its picture is a child of the marker, so it goes with it
                if (CoresChanged != null) CoresChanged(collected, total);
                break;
            }
        }
    }

    private void UpdateDoors(CoopHealth[] players)
    {
        float reach = plateReach * tile;
        for (int d = 0; d < doorOpen.Count; d++)
        {
            StageDoor door = stage.doors[d];
            if (door == null) continue;

            int counted = 0;
            bool every = true;
            int plateIndex = 0;   // the art counts only plates that exist, so count the same way
            for (int p = 0; p < door.plates.Count; p++)
            {
                Transform plate = door.plates[p];
                if (plate == null) continue;

                bool held = StageMarkerArt.HeldByCrate(plate.position, reach) || (robotPressesPlates && RobotNear(players, plate.position, reach));
                if (art != null) art.SetPlatePressed(d, plateIndex, held);
                plateIndex++;

                counted++;
                if (!held) every = false;
            }

            bool all = counted > 0 && every;
            bool open;
            if (door.latchOpen)
            {
                if (all) doorLatched[d] = true;
                open = doorLatched[d];
            }
            else
            {
                open = all;
            }
            SetDoor(d, open);
        }
    }

    private static bool RobotNear(CoopHealth[] players, Vector3 at, float reach)
    {
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] != null && Vector2.Distance(players[i].transform.position, at) <= reach) return true;
        }
        return false;
    }

    private void SetDoor(int d, bool open)
    {
        doorOpen[d] = open;
        for (int c = 0; c < doorColliders[d].Count; c++)
        {
            if (doorColliders[d][c] != null) doorColliders[d][c].enabled = !open;
        }
        if (art != null) art.SetDoorOpen(d, open);
    }

    private void UpdateHatch(CoopHealth[] players)
    {
        hatchUnlocked = !requireAllCores || collected >= total;
        if (art != null) art.SetHatchUnlocked(hatchUnlocked);

        if (!hatchUnlocked || roomCleared || stage.exitHatch == null) return;

        float reach = stage.exitHatchRadius * tile;
        if (!RobotNear(players, stage.exitHatch.position, reach)) return;

        roomCleared = true;
        if (RoomCleared != null) RoomCleared(stage);
        StageBanner.Show(this, "ROOM CLEAR", stage.Title, StageUi.Teal, 1.4f);

        if (!string.IsNullOrEmpty(nextSceneName))
        {
            string scene = StageUi.ResolveScene(nextSceneName);
            if (scene != null) StageUi.FadeAndLoad(this, scene);
            else Debug.LogWarning("Stage Marker Play: the scene '" + nextSceneName + "' is not in Build Settings.", this);
        }
    }

    // ------------------------------------------------------------------ the counter

    private void UpdateCounter()
    {
        bool show = showCoreCounter && total > 0;
        if (!show)
        {
            if (counterCanvas != null) counterCanvas.gameObject.SetActive(false);
            return;
        }

        if (counterCanvas == null)
        {
            counterCanvas = StageUi.CreateCanvas("Core Counter", 800);
            counterText = StageUi.Label("Counter", counterCanvas.transform, "", 40f, StageUi.Text, TextAlignmentOptions.Center, FontStyles.Bold);
            counterText.characterSpacing = 6f;
            counterText.raycastTarget = false;
            StageUi.Top(counterText.rectTransform, new Vector2(900f, 60f), 24f);
        }
        counterCanvas.gameObject.SetActive(true);

        bool done = collected >= total;
        counterText.text = "CORES " + collected + " / " + total + (done && hatchUnlocked ? "   -   EXIT OPEN" : "");
        counterText.color = done ? StageUi.Teal : StageUi.Text;
    }

    // ------------------------------------------------------------------ for your own scripts

    /// <summary>Puts every core back, closes the doors and locks the hatch again. Call it from a Retry that does not reload the scene.</summary>
    public void ResetRoom()
    {
        for (int i = 0; i < taken.Length; i++)
        {
            if (taken[i] && stage.cores[i] != null) stage.cores[i].gameObject.SetActive(true);
            taken[i] = false;
        }
        collected = 0;

        for (int d = 0; d < doorOpen.Count; d++)
        {
            doorLatched[d] = false;
            SetDoor(d, false);
        }

        roomCleared = false;
        hatchUnlocked = !requireAllCores || total == 0;
        if (CoresChanged != null) CoresChanged(collected, total);
    }
}
