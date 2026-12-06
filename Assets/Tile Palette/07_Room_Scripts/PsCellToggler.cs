using System.Collections.Generic;
using Ilumisoft.HealthSystem;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// TILES THAT CHANGE, for the Polarity Shift rooms. One script, two behaviours (Mode):
///
///   Crumble   a tile cracks while a player stands on it, vanishes after "Crumble Delay", and comes back "Restore Seconds" later.
///             On a raised level the player then drops to the level below (or into the void: that is the falling-off-the-stage gimmick).
///   Cycle     a tile goes through  ON (the real tile, e.g. Electric Floor)  ->  OFF (nothing)  ->  WARN (a harmless "Warn Tile")  ->  ON ...
///             The game's hazard scripts read the TILE NAME, so while the tile is gone or is the warning tile, nothing hurts.
///             "Phase Offset" lets two groups run out of step, so one row is always safe to cross.
///
/// "Cells" are the cells of "Tilemap" this script looks after. Whatever tile each cell has when the game starts is the ON tile (Cycle can be
/// told a different one with "On Tile"). It waits while the game is paused (TrapBase.Paused) and starts over when the floor is restarted.
/// </summary>
public class PsCellToggler : MonoBehaviour
{
    public enum Mode { Crumble, Cycle }

    [SerializeField] private Tilemap tilemap;
    [SerializeField] private Vector3Int[] cells = new Vector3Int[0];
    [SerializeField] private Mode mode = Mode.Crumble;

    [Header("Crumble")]
    [SerializeField, Min(0.05f)] private float crumbleDelay = 0.7f;
    [SerializeField, Min(0.5f)] private float restoreSeconds = 4f;
    [SerializeField] private Color crackColor = new Color(1f, 0.45f, 0.35f, 1f);

    [Header("Cycle")]
    [Tooltip("Leave empty to use the tile that is on each cell when the game starts.")]
    [SerializeField] private TileBase onTile;
    [Tooltip("Harmless tile shown just before the real one comes back (a warning). Leave empty for no warning.")]
    [SerializeField] private TileBase warnTile;
    [SerializeField, Min(0.1f)] private float onSeconds = 2f;
    [SerializeField, Min(0.1f)] private float offSeconds = 2.5f;
    [SerializeField, Min(0f)] private float warnSeconds = 0.8f;
    [Tooltip("Starts the cycle this many seconds in (use it to run two groups out of step).")]
    [SerializeField] private float phaseOffset = 0f;

    private TileBase[] original;
    private float[] timers;      // crumble: seconds stood on (>0) or seconds until restore (<0)
    private bool[] gone;
    private float clock;

    private void OnEnable()
    {
        FloorManager.OnFloorRestarted += HandleRestart;
        FloorController.FloorChanged += HandleChanged;
        Capture();
    }

    private void OnDisable()
    {
        FloorManager.OnFloorRestarted -= HandleRestart;
        FloorController.FloorChanged -= HandleChanged;
        RestoreAll();
    }

    private void HandleRestart() { RestoreAll(); clock = 0f; }
    private void HandleChanged(int floor) { RestoreAll(); clock = 0f; }

    private void Capture()
    {
        if (tilemap == null || cells == null) return;
        original = new TileBase[cells.Length];
        timers = new float[cells.Length];
        gone = new bool[cells.Length];
        for (int i = 0; i < cells.Length; i++)
        {
            original[i] = tilemap.GetTile(cells[i]);
        }
        clock = 0f;
    }

    private void RestoreAll()
    {
        if (tilemap == null || original == null) return;
        for (int i = 0; i < cells.Length; i++)
        {
            Show(i, TileFor(i));
            timers[i] = 0f;
            gone[i] = false;
        }
    }

    private TileBase TileFor(int i)
    {
        return onTile != null && mode == Mode.Cycle ? onTile : original[i];
    }

    private void Update()
    {
        if (tilemap == null) return;
        if (original == null) Capture();
        if (original == null || TrapBase.Paused) return;

        if (mode == Mode.Crumble) UpdateCrumble();
        else UpdateCycle();
    }

    // ---------------------------------------------------------------- crumble

    private void UpdateCrumble()
    {
        HashSet<Vector3Int> stood = new HashSet<Vector3Int>();
        for (int n = 1; n <= TrapPlayers.MaxPlayers; n++)
        {
            CoopHealth p = CoopHealth.Get(n);
            if (!TrapPlayers.CanBeHurt(p)) continue;   // alive, counts and on the ground (a jumper does not set it off)

            Vector3Int c = tilemap.WorldToCell(p.transform.position);
            c.z = 0;
            stood.Add(c);
        }

        for (int i = 0; i < cells.Length; i++)
        {
            Vector3Int cell = new Vector3Int(cells[i].x, cells[i].y, 0);

            if (gone[i])
            {
                timers[i] -= Time.deltaTime;
                if (timers[i] <= -restoreSeconds)
                {
                    Show(i, original[i]);
                    gone[i] = false;
                    timers[i] = 0f;
                }
                continue;
            }

            if (original[i] == null) continue;

            if (stood.Contains(cell))
            {
                timers[i] += Time.deltaTime;
                Tint(i, Color.Lerp(Color.white, crackColor, Mathf.Clamp01(timers[i] / crumbleDelay)));

                if (timers[i] >= crumbleDelay)
                {
                    Show(i, null);
                    gone[i] = true;
                    timers[i] = 0f;
                }
            }
            else if (timers[i] > 0f)
            {
                timers[i] = Mathf.Max(0f, timers[i] - Time.deltaTime * 0.5f);   // steps off in time: it slowly heals
                Tint(i, Color.Lerp(Color.white, crackColor, Mathf.Clamp01(timers[i] / crumbleDelay)));
            }
        }
    }

    // ---------------------------------------------------------------- cycle

    private void UpdateCycle()
    {
        clock += Time.deltaTime;

        float period = onSeconds + offSeconds + warnSeconds;
        float t = Mathf.Repeat(clock + phaseOffset, period);

        for (int i = 0; i < cells.Length; i++)
        {
            TileBase wanted;
            if (t < onSeconds) wanted = TileFor(i);
            else if (t < onSeconds + offSeconds) wanted = null;
            else wanted = warnTile;

            Vector3Int cell = new Vector3Int(cells[i].x, cells[i].y, 0);
            if (tilemap.GetTile(cell) != wanted) tilemap.SetTile(cell, wanted);
        }
    }

    // ---------------------------------------------------------------- helpers

    private void Show(int i, TileBase tile)
    {
        Vector3Int cell = new Vector3Int(cells[i].x, cells[i].y, 0);
        tilemap.SetTile(cell, tile);
        if (tile != null) Tint(i, Color.white);
    }

    private void Tint(int i, Color color)
    {
        Vector3Int cell = new Vector3Int(cells[i].x, cells[i].y, 0);
        if (tilemap.GetTile(cell) == null) return;
        tilemap.SetTileFlags(cell, TileFlags.None);
        tilemap.SetColor(cell, color);
    }
}
