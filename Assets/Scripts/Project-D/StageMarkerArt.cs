// StageMarkerArt.cs - Project D "Polarity Shift"
// Gives the bare markers on a StageDefinition (pressure plates, door blocks, exit hatch, energy cores) real pictures from the
// Tile_Palette, so they can be seen and used in the Scene view and in the game.
// Source: written with Claude (Anthropic) for Project D. Art: the SciFi_Tileset_Pixel spritesheet through the "Polarity Shift Rooms"
// palette (Decor_Pad_Plus, Decor_Laser_Gate_Red, Decor_Laser_Gate_Off) - give it a CREDITS.md entry like the rest of the art.
// This file only DRAWS the markers. Picking up cores, pressing plates, opening doors and the exit hatch are in StageMarkerPlay.cs, and the
// picture asset class is in StageMarkerSkin.cs (Unity needs each of those in a file with the same name as the class).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Ilumisoft.HealthSystem;
#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// Put on the same object as a Stage Definition (the link tool and the game both add it for you). It draws a picture on every marker of
/// that stage: the plates, the door blocks, the exit hatch and the energy cores. Nothing is saved into the scene: the pictures are made
/// when the scene opens (and live in the Scene view while you edit), so adding a door or a core with the Stage Definition buttons
/// gives it a picture right away.
///
///   NO SKIN YET?   Every marker still gets a coloured square (the same colours as its gizmo), so nothing is ever invisible.
///   TOO BIG / SMALL?   Tile Size Override. 0 = it measures the Grid the room is painted on and fits each picture to one tile.
///   DRAW ORDER     each picture is drawn just above the highest tile painted on its cell, and always UNDER a robot (or crate) standing
///                  on it. Tick Draw Over Player to put the pictures on top of everything instead.
///
/// STATES: Stage Marker Play decides them (and calls SetDoorOpen / SetPlatePressed / SetHatchUnlocked / SetCoreCollected). Auto State
/// is only the fallback for a stage without it: the hatch looks locked until the difficulty's core count is met.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(StageDefinition))]
[AddComponentMenu("Stages/Stage Marker Art")]
public class StageMarkerArt : MonoBehaviour
{
    /// <summary>Every picture object this script makes starts with this name, so old ones can always be found and removed.</summary>
    public const string ArtPrefix = "~Marker Art";

    [Header("Pictures")]
    [Tooltip("The pictures to use. Empty = Resources/StageMarkerSkin (made by Tools > Stages > Link Marker Art To Palette).")]
    public StageMarkerSkin skin;

    [Header("Size (1 = fills one tile)")]
    [Tooltip("0 = measure the Grid the room is painted on. Type a number (world units per tile) only if the pictures come out the wrong size.")]
    [Min(0f)] public float tileSizeOverride = 0f;
    [Range(0.2f, 1.5f)] public float plateSize = 0.9f;
    [Range(0.2f, 1.5f)] public float doorSize = 1f;
    [Range(0.2f, 1.5f)] public float hatchSize = 1f;
    [Range(0.2f, 1.5f)] public float coreSize = 0.75f;

    [Header("Draw order")]
    [Tooltip("Empty = copy the sorting layer of the room's Middleground / Collectable tilemap. Type a sorting layer's name to force one.")]
    public string sortingLayerName = "";
    [Tooltip("How far above the tile under a marker its picture is drawn (at least 1).")]
    public int orderOffset = 1;
    [Tooltip("OFF: a robot standing on a marker is drawn over its picture. ON: the pictures are on the very top sorting layer, over the robot too.")]
    public bool drawOverPlayer = false;

    [Header("Behaviour")]
    [Tooltip("Pictures change by themselves (plate pressed, door open, hatch unlocked). Turn off if your Polarity Room drives them.")]
    public bool autoState = true;
    [Tooltip("The hatch looks locked until the difficulty's core count is met (Easy 1, Medium 3, Hard all).")]
    public bool hatchFollowsCores = true;
    [Tooltip("Turn laser-gate doors a quarter turn when the door runs up-and-down.")]
    public bool rotateDoorsToFit = true;
    [Tooltip("Cores float up and down a little while playing.")]
    public bool bobCores = true;

    // ------------------------------------------------------------------ internals

    private class Piece
    {
        public SpriteRenderer sr;
        public Transform marker;
        public float fraction;
        public int extra;       // order above its neighbours
        public bool crates;     // a crate can stand on this one
    }

    private class PlatePiece : Piece
    {
        public bool pressed;
    }

    private class DoorPiece
    {
        public StageDoor door;
        public readonly List<Piece> blocks = new List<Piece>();
        public readonly List<PlatePiece> plates = new List<PlatePiece>();
        public bool open;
        public bool latched;
    }

    private struct DrawOrder
    {
        public int layerId;
        public int order;
        public int unityLayer;
    }

    private static readonly Color PlateColor = new Color(1.00f, 0.90f, 0.25f, 1f);
    private static readonly Color DoorColor = new Color(1.00f, 0.30f, 0.30f, 1f);
    private static readonly Color DoorOpenColor = new Color(1.00f, 0.30f, 0.30f, 0.25f);
    private static readonly Color HatchOpenColor = new Color(0.30f, 1.00f, 0.55f, 1f);

    private StageDefinition stage;
    private StageMarkerSkin activeSkin;
    private readonly List<DoorPiece> doorPieces = new List<DoorPiece>();      // same order as stage.doors (an entry is null for a null door)
    private readonly List<PlatePiece> platePieces = new List<PlatePiece>();
    private readonly List<Piece> corePieces = new List<Piece>();              // same order as stage.cores
    private Piece hatchPiece;
    private readonly List<Piece> allPieces = new List<Piece>();
    private readonly List<TilemapRenderer> tileRenderers = new List<TilemapRenderer>();
    private bool hatchUnlocked;
    private bool built;
    private int signature;
    private float cell = 1f;
    private DrawOrder floorOrder;
    private DrawOrder pickupOrder;

    private static Sprite _square;
    private static bool warnedNoSkin;
    private StageMarkerPlay play;

    // ------------------------------------------------------------------ life cycle

    private void OnEnable()
    {
        stage = GetComponent<StageDefinition>();
        Build(true);
#if UNITY_EDITOR
        EditorApplication.hierarchyChanged += OnHierarchyChanged;
#endif
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        EditorApplication.hierarchyChanged -= OnHierarchyChanged;
#endif
        RemoveAllArt();
    }

    // When Stage Marker Play is on the stage it decides everything and pushes the states in, so the guessing below is switched off.
    private bool PlayDrivesStates()
    {
        if (play == null) play = GetComponent<StageMarkerPlay>();
        return play != null && play.isActiveAndEnabled;
    }

    private void Update()
    {
        if (!Application.isPlaying || !built) return;

        if (autoState && !PlayDrivesStates())
        {
            UpdatePlates();
            UpdateDoors();
            UpdateHatch();
        }
        if (bobCores) BobCores();
    }

#if UNITY_EDITOR
    private bool refreshQueued;

    private void OnValidate()
    {
        QueueRefresh(true);
    }

    private void OnHierarchyChanged()
    {
        if (!Application.isPlaying) QueueRefresh(false);
    }

    // Never build inside OnValidate / the hierarchy event itself: Unity does not allow creating objects there. Wait one editor tick.
    private void QueueRefresh(bool force)
    {
        if (force) signature = int.MinValue;
        if (refreshQueued) return;
        refreshQueued = true;
        EditorApplication.delayCall += () =>
        {
            refreshQueued = false;
            if (this != null && isActiveAndEnabled && !Application.isPlaying) Build(false);
        };
    }
#endif

    /// <summary>Throws the pictures away and makes them again (after you changed the skin, the stage or the settings).</summary>
    [ContextMenu("Rebuild Marker Art")]
    public void Rebuild()
    {
        Build(true);
    }

    // Stages that were made after the link tool was run (a duplicated stage object, a new scene) still get their art in the game.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void HookSceneLoads()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        StageDefinition[] stages = FindObjectsByType<StageDefinition>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < stages.Length; i++)
        {
            if (stages[i] == null) continue;
            if (stages[i].GetComponent<StageMarkerArt>() == null) stages[i].gameObject.AddComponent<StageMarkerArt>();

            // Every puzzle stage gets Stage Marker Play: it is what makes the cores and hatch work (with or without a Polarity Room).
            if (stages[i].mode == StageMode.Puzzle && stages[i].GetComponent<StageMarkerPlay>() == null)
            {
                stages[i].gameObject.AddComponent<StageMarkerPlay>();
            }
        }
    }

    // ------------------------------------------------------------------ building

    private void Build(bool force)
    {
        if (stage == null) stage = GetComponent<StageDefinition>();
        if (stage == null) return;

        activeSkin = skin != null ? skin : Resources.Load<StageMarkerSkin>("StageMarkerSkin");
        if (activeSkin == null && !warnedNoSkin)
        {
            warnedNoSkin = true;
            Debug.LogWarning("Stage Marker Art: no Stage Marker Skin was found, so the markers are coloured squares. "
                           + "Run Tools > Stages > Link Marker Art To Palette (it also repairs a skin asset from an older version).", this);
        }

        int sig = ComputeSignature();
        if (!force && built && sig == signature) return;

        RemoveAllArt();
        signature = sig;
        built = true;

        cell = MeasureCell();
        floorOrder = ResolveOrder(new[] { "Middleground", "Middle", "Floor" });
        pickupOrder = ResolveOrder(new[] { "Collectable", "Collectible", "Pickup", "Middleground" });
        tileRenderers.Clear();
        tileRenderers.AddRange(FindObjectsByType<TilemapRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None));

        // Exit hatch. Locked while any core marker is still active (when the hatch follows the cores).
        if (stage.exitHatch != null)
        {
            hatchUnlocked = HatchShouldBeOpen();
            hatchPiece = MakeArt(stage.exitHatch, "Hatch", hatchUnlocked ? Sk(s => s.hatchUnlocked) : Sk(s => s.hatchLocked),
                                 hatchUnlocked ? HatchOpenColor : DoorColor, hatchSize, floorOrder, 0);
        }

        // Doors and their plates.
        List<Tilemap> walls = FindWallMaps();
        if (stage.doors != null)
        {
            for (int d = 0; d < stage.doors.Count; d++)
            {
                StageDoor door = stage.doors[d];
                if (door == null) { doorPieces.Add(null); continue; }

                DoorPiece dp = new DoorPiece();
                dp.door = door;
                bool turn = rotateDoorsToFit && IsVerticalDoor(door, walls);

                for (int b = 0; b < door.doorBlocks.Count; b++)
                {
                    Transform block = door.doorBlocks[b];
                    if (block == null) continue;
                    Piece piece = MakeArt(block, "Door", Sk(s => s.doorClosed), DoorColor, doorSize, floorOrder, 1);
                    if (turn) piece.sr.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
                    dp.blocks.Add(piece);
                }

                for (int p = 0; p < door.plates.Count; p++)
                {
                    Transform plate = door.plates[p];
                    if (plate == null) continue;

                    PlatePiece existing = null;   // one plate marker can belong to several doors: draw it once
                    for (int k = 0; k < platePieces.Count; k++)
                    {
                        if (platePieces[k].marker == plate) { existing = platePieces[k]; break; }
                    }
                    if (existing == null)
                    {
                        existing = new PlatePiece();
                        Piece made = MakeArt(plate, "Plate", Sk(s => s.plate), PlateColor, plateSize, floorOrder, 0);
                        made.crates = true;
                        existing.sr = made.sr;
                        existing.marker = made.marker;
                        existing.fraction = made.fraction;
                        platePieces.Add(existing);
                    }
                    dp.plates.Add(existing);
                }

                doorPieces.Add(dp);
            }
        }

        // Energy cores.
        if (stage.cores != null)
        {
            for (int c = 0; c < stage.cores.Count; c++)
            {
                Transform core = stage.cores[c];
                corePieces.Add(core == null ? null : MakeArt(core, "Core", Sk(s => s.core), StageDefinition.CoreGizmoColor, coreSize, pickupOrder, 1));
            }
        }

        LateUpdate();   // put everything on the right layer straight away
    }

    private Sprite Sk(System.Func<StageMarkerSkin, Sprite> pick)
    {
        return activeSkin != null ? pick(activeSkin) : null;
    }

    private Piece MakeArt(Transform marker, string kind, Sprite sprite, Color placeholder, float fraction, DrawOrder placement, int extraOrder)
    {
        GameObject go = new GameObject(ArtPrefix + " " + kind);
        go.layer = placement.unityLayer;
        if (!Application.isPlaying) go.hideFlags = HideFlags.HideAndDontSave;   // seen while editing, never saved into the scene

        Transform t = go.transform;
        t.SetParent(marker, false);
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sortingLayerID = placement.layerId;
        sr.sortingOrder = placement.order + orderOffset + extraOrder;

        Piece piece = new Piece();
        piece.sr = sr;
        piece.marker = marker;
        piece.fraction = fraction;
        piece.extra = extraOrder;
        allPieces.Add(piece);
        Apply(piece, sprite, placeholder);
        return piece;
    }

    /// <summary>Puts a picture on a piece and sizes it to the tile. No picture = a coloured square, so the marker is never invisible.</summary>
    private void Apply(Piece piece, Sprite sprite, Color placeholder)
    {
        if (piece == null || piece.sr == null) return;

        bool real = sprite != null;
        piece.sr.sprite = real ? sprite : Square();
        piece.sr.color = real ? Color.white : placeholder;
        Fit(piece.sr.transform, piece.sr.sprite, cell * piece.fraction);
    }

    private static void Fit(Transform t, Sprite sprite, float worldSize)
    {
        if (sprite == null) return;

        Vector3 size = sprite.bounds.size;
        Vector3 parent = t.parent != null ? t.parent.lossyScale : Vector3.one;
        float w = Mathf.Max(size.x * Mathf.Abs(parent.x), 0.0001f);
        float h = Mathf.Max(size.y * Mathf.Abs(parent.y), 0.0001f);
        t.localScale = new Vector3(worldSize / w, worldSize / h, 1f);
    }

    private static Sprite Square()
    {
        if (_square != null) return _square;

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
        tex.Apply();
        tex.hideFlags = HideFlags.HideAndDontSave;

        _square = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);   // 2 pixels at 2 per unit = exactly 1 unit
        _square.hideFlags = HideFlags.HideAndDontSave;
        return _square;
    }

    private void RemoveAllArt()
    {
        built = false;
        doorPieces.Clear();
        platePieces.Clear();
        corePieces.Clear();
        allPieces.Clear();
        hatchPiece = null;

        if (stage == null) return;

        // Sweep by name instead of trusting the lists: after a script recompile the old pictures are still there but the lists are empty.
        Sweep(stage.exitHatch);
        if (stage.doors != null)
        {
            for (int d = 0; d < stage.doors.Count; d++)
            {
                StageDoor door = stage.doors[d];
                if (door == null) continue;
                for (int b = 0; b < door.doorBlocks.Count; b++) Sweep(door.doorBlocks[b]);
                for (int p = 0; p < door.plates.Count; p++) Sweep(door.plates[p]);
            }
        }
        if (stage.cores != null)
        {
            for (int c = 0; c < stage.cores.Count; c++) Sweep(stage.cores[c]);
        }
    }

    private static void Sweep(Transform marker)
    {
        if (marker == null) return;
        for (int i = marker.childCount - 1; i >= 0; i--)
        {
            Transform child = marker.GetChild(i);
            if (child.name.StartsWith(ArtPrefix))
            {
                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }
        }
    }

    private int ComputeSignature()
    {
        int h = 17;
        h = h * 31 + Id(stage.exitHatch);
        if (stage.doors != null)
        {
            h = h * 31 + stage.doors.Count;
            for (int d = 0; d < stage.doors.Count; d++)
            {
                StageDoor door = stage.doors[d];
                if (door == null) { h = h * 31; continue; }
                for (int b = 0; b < door.doorBlocks.Count; b++) h = h * 31 + Id(door.doorBlocks[b]);
                for (int p = 0; p < door.plates.Count; p++) h = h * 31 + Id(door.plates[p]);
            }
        }
        if (stage.cores != null)
        {
            for (int c = 0; c < stage.cores.Count; c++) h = h * 31 + Id(stage.cores[c]);
        }

        StageMarkerSkin s = activeSkin;
        h = h * 31 + (s != null ? s.GetHashCode() : 0);
        if (s != null)
        {
            h = h * 31 + Id(s.plate) + Id(s.platePressed) * 3 + Id(s.doorClosed) * 5 + Id(s.doorOpen) * 7
                + Id(s.hatchLocked) * 11 + Id(s.hatchUnlocked) * 13 + Id(s.core) * 17;
        }
        return h;
    }

    private static int Id(Object o)
    {
        return o != null ? o.GetHashCode() : 0;
    }

    // ------------------------------------------------------------------ measuring the room

    /// <summary>World size of the picture slot a marker sits in. Shared with Stage Marker Play so art and interaction agree.</summary>
    public float TileSize { get { return cell; } }

    private float MeasureCell()
    {
        return MeasureTile(this, tileSizeOverride);
    }

    /// <summary>
    /// How big one tile is in the world. Measured from the Grid of the room's own tilemaps first (the same grid the markers snap to and the
    /// wall check reads), then any Grid above the stage, then any Grid in the scene. overrideSize above 0 wins over all of that.
    /// </summary>
    public static float MeasureTile(Component from, float overrideSize)
    {
        if (overrideSize > 0f) return overrideSize;

        Grid grid = null;
        Tilemap[] maps = from.GetComponentsInChildren<Tilemap>(true);
        if (maps.Length > 0) grid = maps[0].layoutGrid;
        if (grid == null) grid = from.GetComponentInParent<Grid>();
        if (grid == null) grid = FindAnyObjectByType<Grid>();
        if (grid != null)
        {
            Vector3 scale = grid.transform.lossyScale;
            float w = grid.cellSize.x * Mathf.Abs(scale.x);
            float h = grid.cellSize.y * Mathf.Abs(scale.y);
            float c = Mathf.Min(w, h);
            if (c > 0.0001f) return c;
        }
        return 1f;
    }

    // Copies the sorting layer, order and Unity layer of the best matching tilemap (one under this stage wins, then one on the same Grid),
    // so the art lands in the same camera layer and the same sorting layer as the room it belongs to.
    private DrawOrder ResolveOrder(string[] preferredNames)
    {
        DrawOrder result = new DrawOrder();
        result.layerId = 0;
        result.order = 0;
        result.unityLayer = gameObject.layer;

        Grid myGrid = GetComponentInParent<Grid>();
        TilemapRenderer best = null;
        int bestScore = -1;

        TilemapRenderer[] all = FindObjectsByType<TilemapRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            TilemapRenderer r = all[i];
            if (r == null) continue;

            int rank = -1;
            string lower = r.gameObject.name.ToLowerInvariant();
            for (int n = 0; n < preferredNames.Length; n++)
            {
                if (lower.Contains(preferredNames[n].ToLowerInvariant())) { rank = n; break; }
            }
            if (rank < 0) continue;

            int score = (preferredNames.Length - rank) * 10;
            if (r.transform.IsChildOf(transform)) score += 5;
            else if (myGrid != null && r.GetComponentInParent<Grid>() == myGrid) score += 2;

            if (score > bestScore) { bestScore = score; best = r; }
        }

        if (best != null)
        {
            result.layerId = best.sortingLayerID;
            result.order = best.sortingOrder;
            result.unityLayer = best.gameObject.layer;
        }

        if (!string.IsNullOrEmpty(sortingLayerName))
        {
            int forced = SortingLayer.NameToID(sortingLayerName);
            if (SortingLayer.IsValid(forced)) result.layerId = forced;
        }
        return result;
    }

    private List<Tilemap> FindWallMaps()
    {
        List<Tilemap> walls = new List<Tilemap>();
        Tilemap[] all = FindObjectsByType<Tilemap>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.name.ToLowerInvariant().Contains("wall")) walls.Add(all[i]);
        }
        return walls;
    }

    private bool HasWall(List<Tilemap> walls, Vector3 world)
    {
        for (int i = 0; i < walls.Count; i++)
        {
            if (walls[i].HasTile(walls[i].WorldToCell(world))) return true;
        }
        return false;
    }

    // A laser gate is drawn as a beam from left to right. A door whose blocks are stacked up and down (or one block with wall above and
    // below it) needs the beam turned a quarter turn.
    private bool IsVerticalDoor(StageDoor door, List<Tilemap> walls)
    {
        List<Vector3> points = new List<Vector3>();
        for (int i = 0; i < door.doorBlocks.Count; i++)
        {
            if (door.doorBlocks[i] != null) points.Add(door.doorBlocks[i].position);
        }

        if (points.Count >= 2)
        {
            float minX = points[0].x, maxX = points[0].x, minY = points[0].y, maxY = points[0].y;
            for (int i = 1; i < points.Count; i++)
            {
                minX = Mathf.Min(minX, points[i].x); maxX = Mathf.Max(maxX, points[i].x);
                minY = Mathf.Min(minY, points[i].y); maxY = Mathf.Max(maxY, points[i].y);
            }
            return (maxY - minY) > (maxX - minX) + 0.01f * cell;
        }

        if (points.Count == 1)
        {
            Vector3 at = points[0];
            bool left = HasWall(walls, at + Vector3.left * cell);
            bool right = HasWall(walls, at + Vector3.right * cell);
            bool up = HasWall(walls, at + Vector3.up * cell);
            bool down = HasWall(walls, at + Vector3.down * cell);
            return up && down && !(left && right);
        }
        return false;
    }

    // ------------------------------------------------------------------ draw order

    private void LateUpdate()
    {
        if (!built) return;
        for (int i = 0; i < allPieces.Count; i++) Place(allPieces[i]);
    }

    // Is (layer, order) drawn on top of (otherLayer, otherOrder)?
    private static bool DrawsAbove(int layer, int order, int otherLayer, int otherOrder)
    {
        int a = SortingLayer.GetLayerValueFromID(layer);
        int b = SortingLayer.GetLayerValueFromID(otherLayer);
        return a != b ? a > b : order > otherOrder;
    }

    private void Place(Piece piece)
    {
        if (piece.sr == null || piece.marker == null) return;

        Vector3 at = piece.marker.position;
        int layer = floorOrder.layerId;
        int order = floorOrder.order;
        Material material = PolarityArt.SpriteMaterial;   // the material this project's sprites are known to render with

        // The highest tile painted on this marker's cell, whichever tilemap it is on.
        bool found = false;
        for (int i = 0; i < tileRenderers.Count; i++)
        {
            TilemapRenderer r = tileRenderers[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;

            Tilemap map = r.GetComponent<Tilemap>();
            Vector3Int c = map.WorldToCell(new Vector3(at.x, at.y, map.transform.position.z));
            c.z = 0;
            if (!map.HasTile(c)) continue;
            if (found && !DrawsAbove(r.sortingLayerID, r.sortingOrder, layer, order)) continue;

            found = true;
            layer = r.sortingLayerID;
            order = r.sortingOrder;
            if (PolarityArt.SpriteMaterial == null) material = r.sharedMaterial;
        }
        int tileLayer = layer, tileOrder = order;
        order += Mathf.Max(1, orderOffset) + piece.extra;

        if (!string.IsNullOrEmpty(sortingLayerName))
        {
            int forced = SortingLayer.NameToID(sortingLayerName);
            if (SortingLayer.IsValid(forced)) layer = forced;
        }

        if (drawOverPlayer)
        {
            SortingLayer[] layers = SortingLayer.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].value > SortingLayer.GetLayerValueFromID(layer)) layer = layers[i].id;
            }
            order = 30000 + piece.extra;
        }
        else if (Application.isPlaying)
        {
            StayUnderMovers(piece, at, found, tileLayer, tileOrder, ref layer, ref order);
        }

        piece.sr.sortingLayerID = layer;
        piece.sr.sortingOrder = order;
        if (material != null && piece.sr.sharedMaterial != material) piece.sr.sharedMaterial = material;
    }

    // Whatever stands on a marker (a robot, or the crate on a plate) is drawn over its picture.
    private void StayUnderMovers(Piece piece, Vector3 at, bool onTile, int tileLayer, int tileOrder, ref int layer, ref int order)
    {
        List<Transform> movers = new List<Transform>();
        for (int i = 0; i < CoopHealth.Players.Count; i++)
        {
            CoopHealth p = CoopHealth.Players[i];
            if (p != null && Vector2.Distance(PolarityPlayer.Center(p), at) <= cell * 1.25f) movers.Add(p.transform);
        }
        if (piece.crates)
        {
            Collider2D[] hits = Physics2D.OverlapCircleAll(at, 0.45f * cell);
            for (int i = 0; i < hits.Length; i++)
            {
                Rigidbody2D body = hits[i].attachedRigidbody;
                if (body != null && body.bodyType != RigidbodyType2D.Static) movers.Add(body.transform);
            }
        }

        for (int m = 0; m < movers.Count; m++)
        {
            SpriteRenderer[] parts = movers[m].GetComponentsInChildren<SpriteRenderer>();
            for (int i = 0; i < parts.Length; i++)
            {
                SpriteRenderer part = parts[i];
                if (!part.enabled || part.name.Contains("Shadow") || part.name.StartsWith(ArtPrefix)) continue;

                // A sprite inside a Sorting Group is drawn where the group says.
                SortingGroup group = part.GetComponentInParent<SortingGroup>();
                bool grouped = group != null && group.enabled;
                int moverLayer = grouped ? group.sortingLayerID : part.sortingLayerID;
                int moverOrder = grouped ? group.sortingOrder : part.sortingOrder;

                if (DrawsAbove(moverLayer, moverOrder, layer, order)) continue;                    // already on top
                if (onTile && !DrawsAbove(moverLayer, moverOrder, tileLayer, tileOrder)) continue;  // the tile hides it anyway
                layer = moverLayer;
                order = moverOrder - 1;
            }
        }
    }

    /// <summary>True when this marker is showing a real sprite (not the coloured square).</summary>
    public bool HasRealArt(Transform marker)
    {
        for (int i = 0; i < allPieces.Count; i++)
        {
            Piece p = allPieces[i];
            if (p.marker == marker && p.sr != null && p.sr.sprite != null && p.sr.sprite != _square) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ states while playing

    // Same rule as the gameplay: DifficultyRules says how many cores open the hatch (PVP: none).
    private bool HatchShouldBeOpen()
    {
        int total = 0, taken = 0;
        if (stage.cores != null)
        {
            for (int i = 0; i < stage.cores.Count; i++)
            {
                Transform core = stage.cores[i];
                if (core == null) continue;
                total++;
                if (!core.gameObject.activeSelf) taken++;
            }
        }
        if (total == 0 || !hatchFollowsCores) return true;
        if (!Application.isPlaying) return false;
        return DifficultyRules.HatchStartsUnlocked || taken >= DifficultyRules.CoresNeeded(total);
    }

    // A crate is a moving physics body that is not a robot. Triggers (the pulse beam, pickups) and the level's own static colliders don't count.
    public static bool HeldByCrate(Vector3 at, float radius)
    {
        Collider2D[] hits = Physics2D.OverlapCircleAll(at, radius);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D c = hits[i];
            if (c == null || c.isTrigger) continue;

            Rigidbody2D body = c.attachedRigidbody;
            if (body == null || body.bodyType == RigidbodyType2D.Static) continue;
            if (c.GetComponentInParent<CoopHealth>() != null) continue;
            return true;
        }
        return false;
    }

    private void UpdatePlates()
    {
        float radius = 0.4f * cell;   // the same size as the plate gizmo (0.4 on a one-unit tile)
        for (int i = 0; i < platePieces.Count; i++)
        {
            PlatePiece plate = platePieces[i];
            if (plate.marker == null) continue;
            ShowPlate(plate, HeldByCrate(plate.marker.position, radius));
        }
    }

    private void ShowPlate(PlatePiece plate, bool pressed)
    {
        if (plate.pressed == pressed) return;
        plate.pressed = pressed;

        Sprite picture = pressed ? Sk(s => s.platePressed) : null;
        if (picture == null) picture = Sk(s => s.plate);
        Apply(plate, picture, pressed ? StageUi.Teal : PlateColor);
    }

    private void UpdateDoors()
    {
        for (int d = 0; d < doorPieces.Count; d++)
        {
            DoorPiece dp = doorPieces[d];
            if (dp == null) continue;

            int counted = 0;
            bool every = true;
            for (int p = 0; p < dp.plates.Count; p++)
            {
                if (dp.plates[p].marker == null) continue;
                counted++;
                if (!dp.plates[p].pressed) every = false;
            }
            bool allPressed = counted > 0 && every;

            bool open;
            if (dp.door.latchOpen)
            {
                if (allPressed) dp.latched = true;
                open = dp.latched;
            }
            else
            {
                open = allPressed;
            }
            ShowDoor(dp, open);
        }
    }

    private void ShowDoor(DoorPiece dp, bool open)
    {
        if (dp.open == open) return;
        dp.open = open;

        Sprite picture = open ? Sk(s => s.doorOpen) : Sk(s => s.doorClosed);
        for (int b = 0; b < dp.blocks.Count; b++) Apply(dp.blocks[b], picture, open ? DoorOpenColor : DoorColor);
    }

    private void UpdateHatch()
    {
        if (hatchPiece == null) return;
        ShowHatch(HatchShouldBeOpen());
    }

    private void ShowHatch(bool unlocked)
    {
        if (hatchPiece == null || hatchUnlocked == unlocked) return;
        hatchUnlocked = unlocked;
        Apply(hatchPiece, unlocked ? Sk(s => s.hatchUnlocked) : Sk(s => s.hatchLocked), unlocked ? HatchOpenColor : DoorColor);
    }

    private void BobCores()
    {
        for (int i = 0; i < corePieces.Count; i++)
        {
            Piece core = corePieces[i];
            if (core == null || core.sr == null || core.marker == null) continue;

            float lift = Mathf.Sin(Time.time * 2.5f + i * 1.3f) * 0.05f * cell;
            core.sr.transform.position = core.marker.position + new Vector3(0f, lift, 0f);
        }
    }

    // ------------------------------------------------------------------ for your own scripts (turn Auto State off first)

    /// <summary>Shows door number doorIndex (its place in Stage Definition > Doors) open or closed.</summary>
    public void SetDoorOpen(int doorIndex, bool open)
    {
        if (doorIndex < 0 || doorIndex >= doorPieces.Count || doorPieces[doorIndex] == null) return;
        ShowDoor(doorPieces[doorIndex], open);
    }

    /// <summary>Shows plate number plateIndex of door number doorIndex pressed or not.</summary>
    public void SetPlatePressed(int doorIndex, int plateIndex, bool pressed)
    {
        if (doorIndex < 0 || doorIndex >= doorPieces.Count || doorPieces[doorIndex] == null) return;
        DoorPiece dp = doorPieces[doorIndex];
        if (plateIndex < 0 || plateIndex >= dp.plates.Count) return;
        ShowPlate(dp.plates[plateIndex], pressed);
    }

    /// <summary>Shows the exit hatch as unlocked (open, green light) or locked (red light).</summary>
    public void SetHatchUnlocked(bool unlocked)
    {
        ShowHatch(unlocked);
    }

    /// <summary>Hides core number coreIndex (its place in Stage Definition > Cores) once it is picked up, or shows it again.</summary>
    public void SetCoreCollected(int coreIndex, bool collected)
    {
        if (coreIndex < 0 || coreIndex >= corePieces.Count || corePieces[coreIndex] == null) return;
        corePieces[coreIndex].sr.gameObject.SetActive(!collected);
    }

    /// <summary>One line for the link tool's report: what was measured and where the art is drawn.</summary>
    public string Describe()
    {
        string layer = SortingLayer.IsValid(floorOrder.layerId) ? SortingLayer.IDToName(floorOrder.layerId) : "Default";
        return name + ": tile = " + cell.ToString("0.###") + " world units, " + platePieces.Count + " plates, " + doorPieces.Count + " doors, "
             + corePieces.Count + " cores, hatch " + (hatchPiece != null ? "yes" : "NO (add one in Stage Definition)")
             + "; drawn just above the tiles under each marker (fallback layer '" + layer + "')";
    }
}

#if UNITY_EDITOR
/// <summary>
/// Tools > Stages > Link Marker Art To Palette. Finds the tiles in your project (Decor_Pad_Plus, Decor_Laser_Gate_Red / Off) and the SciFi
/// spritesheet they come from, fills Assets/Resources/StageMarkerSkin.asset with those sprites, and puts a Stage Marker Art (the pictures)
/// and a Stage Marker Play (the cores, plates, doors and hatch working) on every Stage Definition in the open scene.
/// Safe to run again whenever you like: it only refills the skin and re-links the stages.
/// </summary>
public static class StageMarkerArtLinker
{
    private const string SkinFolder = "Assets/Resources";
    private const string SkinPath = SkinFolder + "/StageMarkerSkin.asset";

    [MenuItem("Tools/Stages/Link Marker Art To Palette")]
    public static void Link()
    {
        StageMarkerSkin skin = GetOrCreateSkin();

        Sprite pad = FromTile("Decor_Pad_Plus");
        Sprite gateRed = FromTile("Decor_Laser_Gate_Red");
        Sprite gateOff = FromTile("Decor_Laser_Gate_Off");
        List<Sprite> sheet = LoadSheet(pad != null ? pad : (gateRed != null ? gateRed : gateOff));

        StringBuilder report = new StringBuilder("Stage Marker Art: linked to the palette.\n");
        int missing = 0;

        Undo.RecordObject(skin, "Link Marker Art");
        skin.plate         = Pick(report, ref missing, "Plate",          pad,      Sheet(sheet, 40, 0, 64));
        skin.platePressed  = Pick(report, ref missing, "Plate pressed",  null,     Sheet(sheet, 49, 144, 64));
        skin.doorClosed    = Pick(report, ref missing, "Door closed",    gateRed,  Sheet(sheet, 64, 64, 32));
        skin.doorOpen      = Pick(report, ref missing, "Door open",      gateOff,  Sheet(sheet, 63, 48, 32));
        skin.hatchLocked   = Pick(report, ref missing, "Hatch locked",   null,     Sheet(sheet, 39, 144, 80));
        skin.hatchUnlocked = Pick(report, ref missing, "Hatch unlocked", null,     Sheet(sheet, 38, 128, 80));
        skin.core          = Pick(report, ref missing, "Energy core",    null,     Sheet(sheet, 58, 128, 48));
        if (skin.core == null)
        {
            missing--;   // the line above counted it; the battery may still rescue it
            skin.core = Pick(report, ref missing, "Energy core (battery tile)", FromTile("Decor_Battery_Cell"), null);
        }
        EditorUtility.SetDirty(skin);
        AssetDatabase.SaveAssets();

        StageDefinition[] stages = Object.FindObjectsByType<StageDefinition>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (stages.Length == 0)
        {
            report.AppendLine("No Stage Definition in the open scene. Open the Puzzle scene and run this again to link its stages.");
        }
        for (int i = 0; i < stages.Length; i++)
        {
            StageDefinition s = stages[i];

            StageMarkerArt art = s.GetComponent<StageMarkerArt>();
            if (art == null) art = Undo.AddComponent<StageMarkerArt>(s.gameObject);
            Undo.RecordObject(art, "Link Marker Art");
            art.skin = skin;
            EditorUtility.SetDirty(art);

            if (s.mode == StageMode.Puzzle && s.GetComponent<StageMarkerPlay>() == null) Undo.AddComponent<StageMarkerPlay>(s.gameObject);

            art.Rebuild();
            EditorSceneManager.MarkSceneDirty(s.gameObject.scene);
            report.AppendLine(art.Describe());
        }

        Selection.activeObject = skin;
        EditorGUIUtility.PingObject(skin);
        Debug.Log(report.ToString(), skin);

        if (missing > 0)
        {
            EditorUtility.DisplayDialog("Stage Marker Art", missing + " sprite(s) were not found, so those markers stay coloured squares.\n\n"
                                      + "See the Console for which ones, or drag sprites into the Stage Marker Skin by hand.", "OK");
        }
    }

    // Fills any EMPTY skin slot by itself after scripts compile, so the real art shows without anyone running the menu.
    [InitializeOnLoadMethod]
    private static void AutoFillSoon()
    {
        EditorApplication.delayCall += AutoFill;
    }

    private static void AutoFill()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        StageMarkerSkin skin = GetOrCreateSkin();
        if (skin.plate != null && skin.platePressed != null && skin.doorClosed != null && skin.doorOpen != null
            && skin.hatchLocked != null && skin.hatchUnlocked != null && skin.core != null) return;

        Sprite pad = FromTile("Decor_Pad_Plus");
        Sprite gateRed = FromTile("Decor_Laser_Gate_Red");
        Sprite gateOff = FromTile("Decor_Laser_Gate_Off");
        List<Sprite> sheet = LoadSheet(pad != null ? pad : (gateRed != null ? gateRed : gateOff));

        if (skin.plate == null) skin.plate = pad != null ? pad : Sheet(sheet, 40, 0, 64);
        if (skin.platePressed == null) skin.platePressed = Sheet(sheet, 49, 144, 64);
        if (skin.doorClosed == null) skin.doorClosed = gateRed != null ? gateRed : Sheet(sheet, 64, 64, 32);
        if (skin.doorOpen == null) skin.doorOpen = gateOff != null ? gateOff : Sheet(sheet, 63, 48, 32);
        if (skin.hatchLocked == null) skin.hatchLocked = Sheet(sheet, 39, 144, 80);
        if (skin.hatchUnlocked == null) skin.hatchUnlocked = Sheet(sheet, 38, 128, 80);
        if (skin.core == null) skin.core = Sheet(sheet, 58, 128, 48);
        if (skin.core == null) skin.core = FromTile("Decor_Battery_Cell");

        EditorUtility.SetDirty(skin);
        AssetDatabase.SaveAssets();

        StageMarkerArt[] arts = Object.FindObjectsByType<StageMarkerArt>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < arts.Length; i++) arts[i].Rebuild();

        if (skin.core == null || skin.hatchLocked == null || skin.plate == null)
        {
            Debug.LogWarning("Stage Marker Art: some sprites were not found. Drag them into Assets/Resources/StageMarkerSkin by hand.", skin);
        }
    }

    private static StageMarkerSkin GetOrCreateSkin()
    {
        StageMarkerSkin skin = AssetDatabase.LoadAssetAtPath<StageMarkerSkin>(SkinPath);
        if (skin != null) return skin;

        string[] found = AssetDatabase.FindAssets("t:StageMarkerSkin");
        if (found.Length > 0)
        {
            skin = AssetDatabase.LoadAssetAtPath<StageMarkerSkin>(AssetDatabase.GUIDToAssetPath(found[0]));
            if (skin != null) return skin;
        }

        // A file left over from the first version loads as "missing script" (its class was in the wrong file). Throw it away and start fresh.
        if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(SkinPath))) AssetDatabase.DeleteAsset(SkinPath);
        if (!AssetDatabase.IsValidFolder(SkinFolder)) AssetDatabase.CreateFolder("Assets", "Resources");

        skin = ScriptableObject.CreateInstance<StageMarkerSkin>();
        AssetDatabase.CreateAsset(skin, SkinPath);
        return skin;
    }

    private static Sprite Pick(StringBuilder report, ref int missing, string role, Sprite fromTile, Sprite fromSheet)
    {
        Sprite chosen = fromTile != null ? fromTile : fromSheet;
        if (chosen == null)
        {
            missing++;
            report.AppendLine("  " + role + ": NOT FOUND (a coloured square is used until you drag a sprite into the skin)");
        }
        else
        {
            report.AppendLine("  " + role + ": " + chosen.name + "  <-  " + AssetDatabase.GetAssetPath(chosen));
        }
        return chosen;
    }

    // By name first (spritesheet_40), then by where the sprite sits on the sheet, so a re-sliced sheet with other names still works.
    private static Sprite Sheet(List<Sprite> sheet, int index, float x, float y)
    {
        string wanted = "spritesheet_" + index;
        for (int i = 0; i < sheet.Count; i++)
        {
            if (sheet[i].name == wanted) return sheet[i];
        }
        for (int i = 0; i < sheet.Count; i++)
        {
            if (Mathf.Approximately(sheet[i].rect.x, x) && Mathf.Approximately(sheet[i].rect.y, y)) return sheet[i];
        }
        return null;
    }

    // The sprite of a tile asset found by its file name. Animated tiles give their first frame.
    private static Sprite FromTile(string tileName)
    {
        string[] guids = AssetDatabase.FindAssets(tileName + " t:TileBase");
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (Path.GetFileNameWithoutExtension(path) != tileName) continue;

            TileBase tile = AssetDatabase.LoadAssetAtPath<TileBase>(path);
            if (tile == null) continue;

            Tile plain = tile as Tile;
            if (plain != null && plain.sprite != null) return plain.sprite;

            SerializedObject so = new SerializedObject(tile);
            SerializedProperty frames = so.FindProperty("m_AnimatedSprites");
            if (frames != null && frames.isArray)
            {
                for (int f = 0; f < frames.arraySize; f++)
                {
                    Sprite frame = frames.GetArrayElementAtIndex(f).objectReferenceValue as Sprite;
                    if (frame != null) return frame;
                }
            }
        }
        return null;
    }

    // Every sprite of the SciFi spritesheet. The sheet is found through the palette tiles first (they point at it), then by file name.
    private static List<Sprite> LoadSheet(Sprite hint)
    {
        string path = hint != null ? AssetDatabase.GetAssetPath(hint) : null;

        if (string.IsNullOrEmpty(path))
        {
            string[] guids = AssetDatabase.FindAssets("spritesheet t:Texture2D");
            for (int i = 0; i < guids.Length; i++)
            {
                string candidate = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (Path.GetFileNameWithoutExtension(candidate) != "spritesheet") continue;
                if (path == null || candidate.IndexOf("SciFi", System.StringComparison.OrdinalIgnoreCase) >= 0) path = candidate;
            }
        }

        List<Sprite> sprites = new List<Sprite>();
        if (string.IsNullOrEmpty(path)) return sprites;

        Object[] all = AssetDatabase.LoadAllAssetsAtPath(path);
        for (int i = 0; i < all.Length; i++)
        {
            Sprite s = all[i] as Sprite;
            if (s != null) sprites.Add(s);
        }
        return sprites;
    }
}
#endif
