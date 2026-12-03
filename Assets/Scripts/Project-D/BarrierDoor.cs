using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A barrier door made of one or more cells. It opens when EVERY plate in its list is pressed at the same moment (a room with one plate: that plate).
/// Latch Open (on for every room) keeps it open for good once that has happened, so a crate that is later pushed off a plate can't lock the robot in
/// or crush it. With Latch Open off it closes again when a plate comes up.
/// Opening switches the cell colliders off at once (that is what lets the robot through) and fades the bars out.
/// </summary>
public class BarrierDoor : MonoBehaviour
{
    private readonly List<PressurePlate> plates = new List<PressurePlate>();
    private readonly List<SpriteRenderer> bars = new List<SpriteRenderer>();
    private readonly List<Collider2D> blockers = new List<Collider2D>();
    private bool latch = true;
    private float openAmount;   // 0 closed .. 1 open
    private readonly List<SpriteRenderer> panels = new List<SpriteRenderer>();   // palette mode: the door sprite of each cell

    public bool IsOpen { get; private set; }

    public void Setup(List<PressurePlate> doorPlates, bool latchOpen)
    {
        latch = latchOpen;
        plates.Clear();
        if (doorPlates != null) plates.AddRange(doorPlates);
    }

    public void AddCell(Vector2 worldPos)
    {
        GameObject cell = new GameObject("Door Cell");
        cell.transform.SetParent(transform, false);
        cell.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);

        BoxCollider2D box = cell.AddComponent<BoxCollider2D>();
        box.size = Vector2.one;
        blockers.Add(box);

        PolarityTileSet t = PolarityArt.Tiles;
        if (t != null && t.doorClosed != null)
        {
            // palette: the closed door sprite, swapped for the open doorway when the plate is pressed
            panels.Add(PolarityArt.Make(cell.transform, "Door", t.doorClosed, Color.white, PolarityArt.OrderDoor, worldPos, new Vector2(1f, 1f)));
            return;
        }

        bars.Add(PolarityArt.Make(cell.transform, "Frame", PolarityArt.Square, new Color(0.45f, 0.18f, 0.18f, 1f), PolarityArt.OrderDoor, worldPos, new Vector2(1f, 1f)));
        bars.Add(PolarityArt.Make(cell.transform, "Panel", PolarityArt.Square, new Color(0.80f, 0.28f, 0.28f, 1f), PolarityArt.OrderDoor + 1, worldPos, new Vector2(0.7f, 0.7f)));
    }

    private void Update()
    {
        bool satisfied = plates.Count > 0;
        for (int i = 0; i < plates.Count; i++)
        {
            if (plates[i] == null || !plates[i].IsPressed) { satisfied = false; break; }
        }

        if (satisfied && !IsOpen) SetOpen(true);
        else if (!satisfied && IsOpen && !latch) SetOpen(false);

        openAmount = Mathf.MoveTowards(openAmount, IsOpen ? 1f : 0f, Time.deltaTime * 3.5f);

        PolarityTileSet t = PolarityArt.Tiles;
        for (int i = 0; i < panels.Count; i++)
        {
            if (panels[i] == null || t == null) continue;
            panels[i].sprite = IsOpen && t.doorOpen != null ? t.doorOpen : t.doorClosed;
            panels[i].color = Color.Lerp(new Color(1f, 0.82f, 0.82f, 1f), Color.white, openAmount);
        }
        for (int i = 0; i < bars.Count; i++)
        {
            if (bars[i] == null) continue;
            Color c = Color.Lerp(i % 2 == 0 ? new Color(0.45f, 0.18f, 0.18f, 1f) : new Color(0.80f, 0.28f, 0.28f, 1f), PolarityColors.Good, openAmount);
            c.a = Mathf.Lerp(1f, 0.12f, openAmount);
            bars[i].color = c;
        }
    }

    private void SetOpen(bool open)
    {
        IsOpen = open;
        for (int i = 0; i < blockers.Count; i++)
        {
            if (blockers[i] != null) blockers[i].enabled = !open;
        }
    }
}
