using System;
using UnityEngine;

/// <summary>
/// A pressure plate. It is pressed while the CENTRE of any MagneticCrate is over the plate (inside Half Extent of its middle, both ways).
/// Checking the crate list every physics step (instead of relying on trigger callbacks) makes it consistent: it can't miss a crate that was already on it
/// when the room started, can't be fooled by trigger enter / exit ordering, and works with any number of crates. Only crates press it: the robot can stand on it freely.
///
/// A BarrierDoor listens to a list of plates (Changed fires whenever a plate goes down or comes up).
/// </summary>
public class PressurePlate : MonoBehaviour
{
    [SerializeField, Min(0.05f)] private float halfExtent = 0.4f;

    public bool IsPressed { get; private set; }
    public event Action<PressurePlate> Changed;

    private SpriteRenderer lamp, pad;
    private float glow;

    private void Awake()
    {
        Vector2 p = transform.position;
        PolarityTileSet t = PolarityArt.Tiles;
        if (t != null && t.plate != null)
        {
            // the palette's round pad, with a small lamp that goes green when a crate is on it
            pad = PolarityArt.Make(transform, "Plate Pad", t.plate, Color.white, PolarityArt.OrderPlate, p, new Vector2(0.92f, 0.92f));
            lamp = PolarityArt.Make(transform, "Plate Lamp", PolarityArt.Circle, new Color(0.30f, 0.45f, 0.55f, 1f), PolarityArt.OrderPlate + 1, p, new Vector2(0.26f, 0.26f));
        }
        else
        {
            PolarityArt.Make(transform, "Plate Base", PolarityArt.Square, new Color(0.20f, 0.24f, 0.31f, 1f), PolarityArt.OrderPlate, p, new Vector2(0.86f, 0.86f));
            lamp = PolarityArt.Make(transform, "Plate Lamp", PolarityArt.Square, new Color(0.30f, 0.45f, 0.55f, 1f), PolarityArt.OrderPlate + 1, p, new Vector2(0.62f, 0.62f));
        }
    }

    private void FixedUpdate()
    {
        Vector2 c = transform.position;
        bool now = false;
        for (int i = 0; i < MagneticCrate.All.Count; i++)
        {
            MagneticCrate crate = MagneticCrate.All[i];
            if (crate == null) continue;
            Vector2 d = crate.Position - c;
            if (Mathf.Abs(d.x) <= halfExtent && Mathf.Abs(d.y) <= halfExtent) { now = true; break; }
        }

        if (now == IsPressed) return;
        IsPressed = now;
        if (Changed != null) Changed(this);
    }

    private void Update()
    {
        glow = Mathf.MoveTowards(glow, IsPressed ? 1f : 0f, Time.deltaTime * 6f);
        if (lamp != null) lamp.color = Color.Lerp(new Color(0.30f, 0.45f, 0.55f, 1f), PolarityColors.Good, glow);
        if (pad != null) pad.color = Color.Lerp(Color.white, new Color(0.75f, 1f, 0.85f, 1f), glow);
    }
}
