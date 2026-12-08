using UnityEngine;
using Ilumisoft.HealthSystem;

/// <summary>
/// The exit hatch. Stand on it (the robot's centre within Trigger Radius) to leave the room.
///
/// Unlocked when the difficulty says so: Easy starts unlocked and cores are optional; Normal and Hard need every core in the room first
/// (DifficultyRules.CoresRequired / HatchStartsUnlocked, never decided per room). Standing on a locked hatch only shows a reminder.
/// Leaving goes through PolarityRoom.CompleteRoom: score, the existing results screen (LevelResults), then the next room or the run summary.
/// </summary>
public class ExitHatch : MonoBehaviour
{
    private PolarityRoom room;
    private SpriteRenderer ring, plate;
    private float reminderUntil;
    private float triggerRadius = 0.55f;

    /// <summary>Position and radius come from the room's Stage Definition.</summary>
    public void Setup(PolarityRoom owner, float radius)
    {
        room = owner;
        triggerRadius = radius;
    }

    public bool IsUnlocked
    {
        get
        {
            if (DifficultyRules.HatchStartsUnlocked) return true;
            return room == null || PolarityRun.RoomCores >= room.RequiredCores;
        }
    }

    private void Awake()
    {
        Vector2 p = transform.position;
        PolarityTileSet t = PolarityArt.Tiles;
        if (t != null && t.hatch != null) plate = PolarityArt.Make(transform, "Hatch", t.hatch, Color.white, PolarityArt.OrderPad, p, new Vector2(0.9f, 0.9f));
        else plate = PolarityArt.Make(transform, "Hatch Plate", PolarityArt.Square, new Color(0.14f, 0.17f, 0.22f, 1f), PolarityArt.OrderPad, p, new Vector2(0.9f, 0.9f));
        ring = PolarityArt.Make(transform, "Hatch Ring", PolarityArt.Ring, PolarityColors.Bad, PolarityArt.OrderPad + 1, p, new Vector2(0.8f, 0.8f));
    }

    private void Update()
    {
        bool unlocked = IsUnlocked;
        Color c = unlocked ? PolarityColors.Good : PolarityColors.Bad;
        c.a = unlocked ? 0.7f + 0.3f * Mathf.Sin(Time.time * 4f) : 0.9f;
        ring.color = c;
        if (PolarityArt.Tiles != null && PolarityArt.Tiles.hatch != null) plate.color = unlocked ? Color.white : new Color(1f, 0.6f, 0.6f, 1f);

        if (room == null || room.Completing) return;

        for (int i = 0; i < CoopHealth.Players.Count; i++)
        {
            CoopHealth p = CoopHealth.Players[i];
            if (p == null || !p.IsAlive) continue;
            if (Vector2.Distance(PolarityPlayer.Center(p), transform.position) > triggerRadius) continue;

            if (unlocked) room.CompleteRoom();
            else if (Time.time >= reminderUntil)
            {
                reminderUntil = Time.time + 2f;
                PolarityHud.Toast("HATCH LOCKED - COLLECT THE ENERGY CORE");
            }
            return;
        }
    }
}
