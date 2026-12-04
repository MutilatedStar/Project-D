using UnityEngine;

/// <summary>
/// The sprites Polarity Shift's rooms are drawn with, picked from the project's Tile Palette (Project D > Pixel_Sci-Fi_Tileset_v1.0).
/// Lives at Assets/Resources/PolarityTileSet.asset and is loaded by name. To re-skin the rooms, drag different sprites onto these slots.
/// If the asset is missing, every room object falls back to plain coloured shapes drawn in code, so nothing breaks.
///
/// The rooms' floor and walls are real Tilemaps painted in the Puzzle scene (Grid > Floor / Walls under each room object) using the Tile assets in
/// Tile Palette/Project D/Polarity Shift. The sprites below are for the things that move, change or switch on: crates, plates, doors, cores, hatch, charger,
/// electric floor, arrow traps, and the bevelled wall corners.
/// </summary>
[CreateAssetMenu(fileName = "PolarityTileSet", menuName = "Polarity Shift/Tile Set")]
public class PolarityTileSet : ScriptableObject
{
    public const string ResourceName = "PolarityTileSet";

    [Header("Floor and walls (used when a room has no painted Tilemaps)")]
    public Sprite floorA;
    public Sprite floorB;
    public Sprite floorC;
    public Sprite wallA;
    public Sprite wallB;
    public Sprite wallEdge;

    [Header("Room objects")]
    public Sprite crate;
    public Sprite plate;
    public Sprite doorClosed;
    public Sprite doorOpen;
    public Sprite hatch;
    public Sprite core;
    public Sprite charger;
    public Sprite hazardStripes;   // always-on electric floor
    public Sprite energyGrid;      // timed electric floor
    public Sprite spark;           // the zig-zag drawn over electric floor
    public Sprite trap;            // arrow trap body

    [Header("Rendering")]
    [Tooltip("The material every room sprite and painted room tilemap is drawn with. Set to Material/MT Tileset: the project's own Cainos sprite shader, the same one the player already renders correctly with. " +
             "The URP 'Sprite-Lit-Default' material renders pink in this project, so rooms must not use it. Leave empty only if you want Unity's default sprite material.")]
    public Material spriteMaterial;
    [Tooltip("Colour of the bevelled wall corners (about the average colour of the wall tile).")]
    public Color bevelColor = new Color(0.43f, 0.47f, 0.56f, 1f);

    [Header("Sorting layers the dungeon already uses (by id)")]
    [Tooltip("The layer the robot is drawn on. Floor-level objects sit below the robot on it, crates and items above it.")]
    public int itemLayerId = -1869315837;
    [Tooltip("The layer the walls are drawn on (above the robot).")]
    public int wallLayerId = 714069359;
}
