// StageMarkerSkin.cs - Project D "Polarity Shift"
// The pictures used for the plate, door, exit hatch and energy core markers. One shared asset: Assets/Resources/StageMarkerSkin.asset.
// Source: written with Claude (Anthropic) for Project D. Sprites come from the SciFi_Tileset_Pixel spritesheet in the Tile_Palette.
//
// This class lives in its OWN file on purpose: Unity can only save an asset of this type if the file name matches the class name.

using UnityEngine;

/// <summary>
/// Filled in for you by Tools > Stages > Link Marker Art To Palette. Change any slot here and EVERY stage changes with it.
/// An empty slot is drawn as a coloured square so the marker is never invisible.
/// </summary>
[CreateAssetMenu(fileName = "StageMarkerSkin", menuName = "Stages/Stage Marker Skin")]
public class StageMarkerSkin : ScriptableObject
{
    [Header("Pressure plate")]
    [Tooltip("The plate with nothing on it.")]
    public Sprite plate;
    [Tooltip("The plate while a crate is on it.")]
    public Sprite platePressed;

    [Header("Barrier door (one picture per door block)")]
    [Tooltip("The door while it blocks the way.")]
    public Sprite doorClosed;
    [Tooltip("The door once the plates have opened it.")]
    public Sprite doorOpen;

    [Header("Exit hatch")]
    [Tooltip("The hatch while cores are still missing.")]
    public Sprite hatchLocked;
    [Tooltip("The hatch once it can be used.")]
    public Sprite hatchUnlocked;

    [Header("Energy core")]
    public Sprite core;
}
