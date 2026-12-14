using System;
using System.Collections.Generic;
using UnityEngine;
using Ilumisoft.HealthSystem;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.Tilemaps;
#endif

/// <summary>The two kinds of stage. Puzzle = Level Select (PVP off). Pvp = the PVP menu (PVP on).</summary>
public enum StageMode
{
    Puzzle = 0,
    Pvp = 1
}

/// <summary>One barrier door and the pressure plates that open it. Edited on Stage Definition.</summary>
[Serializable]
public class StageDoor
{
    [Tooltip("Only for you, to tell the doors apart.")]
    public string label = "Door";

    [Tooltip("One marker per tile the door fills.")]
    public List<Transform> doorBlocks = new List<Transform>();

    [Tooltip("ALL of these must hold a crate at the same moment to open the door.")]
    public List<Transform> plates = new List<Transform>();

    [Tooltip("ON: once open it stays open. OFF: it closes again when a plate comes up.")]
    public bool latchOpen = true;
}

/// <summary>
/// ONE STAGE (one room layout) in the Puzzle scene. Put this on an empty object, give it a name, pick a Mode, and place its two
/// spawn points. That is the whole job: the menu list, the level select cards and the player placement are all built from these.
///
///   ADD A STAGE     empty object > Add Component > Stage Definition > right-click the component header >
///                   "Create Spawn Points" > move the two spawn markers into the room > save the scene.
///                   (Or just duplicate an existing Stage object and move it.)
///   REMOVE A STAGE  delete the object, save the scene.
///   RE-ORDER        change Order (lowest first inside its mode).
///   MOVE A START    move the "P1 Spawn" / "P2 Spawn" child objects (blue and orange circles in the Scene view).
///   EXIT HATCH      press "Add Exit Hatch" in the Inspector, then drag the green square.   (Needs Polarity Room on the same object.)
///   DOORS           press "Add Door" (one block + one plate), then drag them. "+ Door Block" / "+ Plate" make a door bigger or
///                   need more plates.                                                      (Needs Polarity Room on the same object.)
///   ENERGY CORES    press "Add Energy Core" for each core the room should have, then drag it. The "Remove" button next to a core
///                   takes it out again. The room counts the cores itself (the hatch and the HUD read that count).
///                                                                                          (Needs Polarity Room on the same object.)
///   DRAGGING        with the stage selected, every marker has a drag handle in the Scene view. Hatch, doors, plates and cores snap to tiles.
///
/// Saving the scene rebuilds Assets/Resources/StageCatalog.asset, which is what the main menu reads.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Stages/Stage Definition")]
public class StageDefinition : MonoBehaviour
{
    public static readonly List<StageDefinition> All = new List<StageDefinition>();

    [Tooltip("Unique id. Leave EMPTY to use the object's name (spaces become dashes).")]
    public string stageId = "";

    [Tooltip("The name shown on the card and the banner. Leave EMPTY to use the object's name.")]
    public string displayName = "";

    [Tooltip("Puzzle = shows in Level Select, PVP off.   Pvp = shows in the PVP menu, PVP on (swords hurt the other player).")]
    public StageMode mode = StageMode.Puzzle;

    [Tooltip("Position in its list (lowest first).")]
    public int order = 0;

    [Tooltip("Picture on the card. Optional: a stage with no picture shows its number.")]
    public Sprite thumbnail;

    [Tooltip("Optional short line under the name.")]
    [TextArea(1, 3)] public string description = "";

    [Header("Where the players start")]
    public Transform player1Spawn;
    public Transform player2Spawn;

    [Header("Exit hatch")]
    public Transform exitHatch;
    [Tooltip("How close to the middle of the hatch the robot's centre must be to leave the room.")]
    [Min(0.1f)] public float exitHatchRadius = 0.55f;

    [Header("Pressure plate doors")]
    public List<StageDoor> doors = new List<StageDoor>();

    [Header("Energy cores")]
    [Tooltip("One marker per energy core in this room. Add a marker to add a core, delete it to remove one. Opening the hatch takes 1 core on Easy, 3 on Medium and all of them on Hard.")]
    public List<Transform> cores = new List<Transform>();

    public string Id { get { return string.IsNullOrEmpty(stageId) ? MakeId(name) : stageId; } }
    public string Title { get { return string.IsNullOrEmpty(displayName) ? name : displayName; } }

    public static string MakeId(string text)
    {
        if (string.IsNullOrEmpty(text)) return "stage";
        return text.Trim().ToLowerInvariant().Replace(' ', '-');
    }

    public static StageDefinition Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] != null && All[i].Id == id) return All[i];
        }
        return null;
    }

    /// <summary>Where this player starts. Players 3 and 4 line up beside Player 1.</summary>
    public Vector3 SpawnFor(int playerNumber)
    {
        Transform t = playerNumber == 2 ? player2Spawn : player1Spawn;
        if (t != null && playerNumber <= 2) return t.position;

        Vector3 basePoint = player1Spawn != null ? player1Spawn.position : transform.position;
        return basePoint + new Vector3(0.5f * Mathf.Max(0, playerNumber - 1), 0f, 0f);
    }

    // ------------------------------------------------------------ which stage the players are in

    // The stage the players were in at the last look. Kept so a stage doesn't flicker on and off while the robot walks around it.
    private static StageDefinition lastPlayed;

    private Rect area;
    private bool areaReady;

    /// <summary>
    /// The rectangle this stage's markers sit in (spawns, hatch, doors, plates, cores) plus half a tile or so of margin. Measured the first
    /// time it is asked for. Rooms don't overlap, so a robot standing on a marker is inside exactly one stage's rectangle.
    /// </summary>
    public Rect PlayArea
    {
        get
        {
            if (!areaReady)
            {
                area = MeasureArea();
                areaReady = true;
            }
            return area;
        }
    }

    private Rect MeasureArea()
    {
        List<Vector3> points = new List<Vector3>();
        AddPoint(points, player1Spawn);
        AddPoint(points, player2Spawn);
        AddPoint(points, exitHatch);
        for (int d = 0; doors != null && d < doors.Count; d++)
        {
            StageDoor door = doors[d];
            if (door == null) continue;
            for (int b = 0; b < door.doorBlocks.Count; b++) AddPoint(points, door.doorBlocks[b]);
            for (int p = 0; p < door.plates.Count; p++) AddPoint(points, door.plates[p]);
        }
        for (int c = 0; cores != null && c < cores.Count; c++) AddPoint(points, cores[c]);
        if (points.Count == 0) points.Add(transform.position);

        float minX = points[0].x, maxX = minX, minY = points[0].y, maxY = minY;
        for (int i = 1; i < points.Count; i++)
        {
            minX = Mathf.Min(minX, points[i].x);
            maxX = Mathf.Max(maxX, points[i].x);
            minY = Mathf.Min(minY, points[i].y);
            maxY = Mathf.Max(maxY, points[i].y);
        }

        const float margin = 0.75f;
        return Rect.MinMaxRect(minX - margin, minY - margin, maxX + margin, maxY + margin);
    }

    private static void AddPoint(List<Vector3> points, Transform marker)
    {
        if (marker != null) points.Add(marker.position);
    }

    /// <summary>
    /// The Puzzle stage the players are in RIGHT NOW (null in a PVP arena). This is what Stage Marker Play asks, again and again, to know
    /// whether its stage is the one to run.
    ///
    /// Why it isn't just StageLauncher.Current: that is only the stage the MENU picked, and it is set once when the scene opens. When the players
    /// go on to the NEXT stage inside the same scene it still names the first one, so the next stage never switched its doors on.
    ///
    ///   first look   the stage the menu picked, if the robot is in it
    ///   after that   the stage whose marker rectangle the robot's centre is in (the smallest one if two overlap)
    ///   in between   the robot is outside every rectangle (a far corner of a big room): the stage it was in stays
    ///   no robot yet the menu's stage, else the stage whose start is nearest the robot
    /// </summary>
    public static StageDefinition CurrentlyPlayed()
    {
        StageDefinition launched = StageLauncher.Current;
        if (launched != null && launched.mode != StageMode.Puzzle)
        {
            lastPlayed = null;
            return null;
        }

        if (lastPlayed != null && (lastPlayed.mode != StageMode.Puzzle || !All.Contains(lastPlayed))) lastPlayed = null;

        CoopHealth player = PolarityPlayer.Current;
        if (player == null)
        {
            if (lastPlayed == null) lastPlayed = launched;
            return lastPlayed;
        }

        Vector2 at = PolarityPlayer.Center(player);
        StageDefinition inside = null;
        float smallest = float.MaxValue;
        for (int i = 0; i < All.Count; i++)
        {
            StageDefinition s = All[i];
            if (s == null || s.mode != StageMode.Puzzle) continue;

            Rect r = s.PlayArea;
            if (!r.Contains(at)) continue;

            if (s == launched && lastPlayed == null) { inside = s; break; }   // first look: the stage the menu picked wins

            float size = r.width * r.height;
            if (size < smallest) { smallest = size; inside = s; }
        }

        if (inside != null) { lastPlayed = inside; return inside; }
        if (lastPlayed != null) return lastPlayed;
        if (launched != null) { lastPlayed = launched; return launched; }

        lastPlayed = Nearest(at);
        return lastPlayed;
    }

    private static StageDefinition Nearest(Vector2 at)
    {
        StageDefinition best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < All.Count; i++)
        {
            StageDefinition s = All[i];
            if (s == null || s.mode != StageMode.Puzzle) continue;

            float d = Vector2.Distance(s.SpawnFor(1), at);
            if (d < bestDistance) { bestDistance = d; best = s; }
        }
        return best;
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        areaReady = false;
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        All.Clear();
        lastPlayed = null;
    }

    [ContextMenu("Create Spawn Points")]
    private void CreateSpawnPoints()
    {
        if (player1Spawn == null) player1Spawn = MakeChild("P1 Spawn", new Vector3(-0.5f, 0f, 0f));
        if (player2Spawn == null) player2Spawn = MakeChild("P2 Spawn", new Vector3(0.5f, 0f, 0f));
    }

    private Transform MakeChild(string childName, Vector3 localPosition)
    {
        GameObject go = new GameObject(childName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPosition;
        return go.transform;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = mode == StageMode.Pvp ? new Color(1f, 0.35f, 0.3f, 1f) : new Color(0.7f, 0.5f, 1f, 1f);
        Gizmos.DrawWireSphere(transform.position, 0.25f);

        if (player1Spawn != null)
        {
            Gizmos.color = new Color(0.30f, 0.60f, 1.00f, 1f);
            Gizmos.DrawWireSphere(player1Spawn.position, 0.3f);
        }
        if (player2Spawn != null)
        {
            Gizmos.color = new Color(1.00f, 0.62f, 0.20f, 1f);
            Gizmos.DrawWireSphere(player2Spawn.position, 0.3f);
        }

        DrawHatchAndDoors();
        DrawCores();

#if UNITY_EDITOR
        Handles.Label(transform.position + Vector3.up * 0.5f, Title + (mode == StageMode.Pvp ? "  (PVP)" : "  (Puzzle)"));
#endif
    }

    private void DrawHatchAndDoors()
    {
        if (exitHatch != null)
        {
            Gizmos.color = new Color(0.30f, 1.00f, 0.55f, 1f);
            Gizmos.DrawWireCube(exitHatch.position, new Vector3(0.9f, 0.9f, 0f));
            Gizmos.DrawWireSphere(exitHatch.position, exitHatchRadius);
            Note(exitHatch.position, "EXIT");
        }

        if (doors == null) return;
        for (int i = 0; i < doors.Count; i++)
        {
            StageDoor door = doors[i];
            if (door == null) continue;

            Transform first = null;
            for (int b = 0; b < door.doorBlocks.Count; b++)
            {
                Transform block = door.doorBlocks[b];
                if (block == null) continue;
                if (first == null) first = block;
                Gizmos.color = new Color(1.00f, 0.30f, 0.30f, 1f);
                Gizmos.DrawWireCube(block.position, Vector3.one);
            }
            if (first != null) Note(first.position, door.label);

            for (int p = 0; p < door.plates.Count; p++)
            {
                Transform plate = door.plates[p];
                if (plate == null) continue;
                Gizmos.color = new Color(1.00f, 0.90f, 0.25f, 1f);
                Gizmos.DrawWireSphere(plate.position, 0.4f);
                if (first != null) Gizmos.DrawLine(plate.position, first.position);
                Note(plate.position, door.label + " plate");
            }
        }
    }

    private void DrawCores()
    {
        if (cores == null) return;
        for (int i = 0; i < cores.Count; i++)
        {
            Transform core = cores[i];
            if (core == null) continue;
            Gizmos.color = CoreGizmoColor;
            Gizmos.DrawWireSphere(core.position, 0.35f);
            Gizmos.DrawWireCube(core.position, new Vector3(0.5f, 0.5f, 0f));
            Note(core.position, "CORE " + (i + 1));
        }
    }

    /// <summary>Colour of the core markers in the Scene view (gizmos and drag handles).</summary>
    public static readonly Color CoreGizmoColor = new Color(0.85f, 0.45f, 1.00f, 1f);

    private static void Note(Vector3 position, string text)
    {
#if UNITY_EDITOR
        Handles.Label(position + Vector3.up * 0.75f, text);
#endif
    }
}

#if UNITY_EDITOR
/// <summary>The Add / Remove buttons and the Scene view drag handles for Stage Definition. Editor only.</summary>
[CustomEditor(typeof(StageDefinition))]
public class StageDefinitionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        StageDefinition stage = (StageDefinition)target;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Edit this stage", EditorStyles.boldLabel);

        if (stage.GetComponent<PolarityRoom>() == null)
        {
            EditorGUILayout.HelpBox("The hatch and doors are only built on stages that also have a Polarity Room component.", MessageType.Info);
        }

        if (stage.exitHatch == null)
        {
            if (GUILayout.Button("Add Exit Hatch"))
            {
                Undo.RecordObject(stage, "Add Exit Hatch");
                stage.exitHatch = NewMarker(stage, "Exit Hatch", Vector2.zero);
                EditorUtility.SetDirty(stage);
            }
        }
        else if (GUILayout.Button("Remove Exit Hatch"))
        {
            Undo.RecordObject(stage, "Remove Exit Hatch");
            Transform old = stage.exitHatch;
            stage.exitHatch = null;
            EditorUtility.SetDirty(stage);
            DeleteMarker(stage, old);
        }

        for (int i = 0; i < stage.doors.Count; i++)
        {
            StageDoor door = stage.doors[i];
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(door.label, GUILayout.Width(90f));

            if (GUILayout.Button("+ Door Block"))
            {
                Undo.RecordObject(stage, "Add Door Block");
                door.doorBlocks.Add(NewMarker(stage, door.label + " Block " + (door.doorBlocks.Count + 1), Vector2.zero));
                EditorUtility.SetDirty(stage);
            }
            if (GUILayout.Button("+ Plate"))
            {
                Undo.RecordObject(stage, "Add Plate");
                door.plates.Add(NewMarker(stage, door.label + " Plate " + (door.plates.Count + 1), Vector2.zero));
                EditorUtility.SetDirty(stage);
            }
            bool remove = GUILayout.Button("Remove", GUILayout.Width(70f));
            EditorGUILayout.EndHorizontal();

            if (remove)
            {
                Undo.RecordObject(stage, "Remove Door");
                stage.doors.RemoveAt(i);
                EditorUtility.SetDirty(stage);
                for (int b = 0; b < door.doorBlocks.Count; b++) DeleteMarker(stage, door.doorBlocks[b]);
                for (int p = 0; p < door.plates.Count; p++) DeleteMarker(stage, door.plates[p]);
                break;
            }
        }

        if (GUILayout.Button("Add Door"))
        {
            Undo.RecordObject(stage, "Add Door");
            StageDoor door = new StageDoor();
            door.label = "Door " + (stage.doors.Count + 1);
            door.doorBlocks.Add(NewMarker(stage, door.label + " Block 1", Vector2.zero));
            door.plates.Add(NewMarker(stage, door.label + " Plate 1", new Vector2(2f, 0f)));
            stage.doors.Add(door);
            EditorUtility.SetDirty(stage);
        }

        EditorGUILayout.Space();
        for (int i = 0; i < stage.cores.Count; i++)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Core " + (i + 1), GUILayout.Width(90f));
            bool removeCore = GUILayout.Button("Remove", GUILayout.Width(70f));
            EditorGUILayout.EndHorizontal();

            if (removeCore)
            {
                Undo.RecordObject(stage, "Remove Energy Core");
                Transform old = stage.cores[i];
                stage.cores.RemoveAt(i);
                EditorUtility.SetDirty(stage);
                DeleteMarker(stage, old);
                break;
            }
        }

        if (GUILayout.Button("Add Energy Core"))
        {
            Undo.RecordObject(stage, "Add Energy Core");
            stage.cores.Add(NewMarker(stage, "Core " + (stage.cores.Count + 1), Vector2.zero));
            EditorUtility.SetDirty(stage);
        }

        if (DoorOnWall(stage))
        {
            EditorGUILayout.HelpBox("A door block sits on a painted wall tile, so the way stays blocked even when the door opens.", MessageType.Warning);
            if (GUILayout.Button("Erase Wall Tiles Under Doors")) EraseWalls(stage);
        }
    }

    private void OnSceneGUI()
    {
        StageDefinition stage = (StageDefinition)target;

        Drag(stage, stage.player1Spawn, new Color(0.30f, 0.60f, 1.00f), false);
        Drag(stage, stage.player2Spawn, new Color(1.00f, 0.62f, 0.20f), false);
        Drag(stage, stage.exitHatch, new Color(0.30f, 1.00f, 0.55f), true);

        for (int i = 0; i < stage.doors.Count; i++)
        {
            StageDoor door = stage.doors[i];
            if (door == null) continue;
            for (int b = 0; b < door.doorBlocks.Count; b++) Drag(stage, door.doorBlocks[b], new Color(1.00f, 0.30f, 0.30f), true);
            for (int p = 0; p < door.plates.Count; p++) Drag(stage, door.plates[p], new Color(1.00f, 0.90f, 0.25f), true);
        }

        for (int c = 0; c < stage.cores.Count; c++) Drag(stage, stage.cores[c], StageDefinition.CoreGizmoColor, true);
    }

    private static void Drag(StageDefinition stage, Transform marker, Color color, bool snap)
    {
        if (marker == null) return;

        Handles.color = color;
        EditorGUI.BeginChangeCheck();
        float size = HandleUtility.GetHandleSize(marker.position) * 0.12f;
        Vector3 moved = Handles.FreeMoveHandle(marker.position, size, Vector3.zero, Handles.DotHandleCap);
        if (!EditorGUI.EndChangeCheck()) return;

        moved.z = marker.position.z;
        Undo.RecordObject(marker, "Move " + marker.name);
        marker.position = snap ? SnapToTile(stage, moved) : moved;
    }

    // Middle of the tile, counted from the stage object (the same grid the room is painted on).
    private static Vector3 SnapToTile(StageDefinition stage, Vector3 world)
    {
        Vector3 local = stage.transform.InverseTransformPoint(world);
        local.x = Mathf.Floor(local.x) + 0.5f;
        local.y = Mathf.Floor(local.y) + 0.5f;
        local.z = 0f;
        return stage.transform.TransformPoint(local);
    }

    // New markers appear in the middle of the Scene view if you are looking at this stage, otherwise next to the Player 1 spawn.
    private static Transform NewMarker(StageDefinition stage, string markerName, Vector2 offset)
    {
        Vector3 spot = stage.player1Spawn != null ? stage.player1Spawn.position + Vector3.right : stage.transform.position;
        SceneView view = SceneView.lastActiveSceneView;
        if (view != null && Vector2.Distance(view.pivot, spot) < 50f) spot = view.pivot;
        spot += (Vector3)offset;

        GameObject go = new GameObject(markerName);
        Undo.RegisterCreatedObjectUndo(go, "Add " + markerName);
        go.transform.SetParent(stage.transform, false);
        go.transform.position = SnapToTile(stage, spot);
        return go.transform;
    }

    // Deletes a marker object, unless another door, a core or the hatch still uses it (or it is not a child of this stage).
    private static void DeleteMarker(StageDefinition stage, Transform marker)
    {
        if (marker == null || marker.parent != stage.transform) return;
        if (stage.exitHatch == marker || stage.player1Spawn == marker || stage.player2Spawn == marker) return;
        if (stage.cores.Contains(marker)) return;
        for (int i = 0; i < stage.doors.Count; i++)
        {
            if (stage.doors[i].doorBlocks.Contains(marker) || stage.doors[i].plates.Contains(marker)) return;
        }
        Undo.DestroyObjectImmediate(marker.gameObject);
    }

    private static List<Tilemap> WallMaps(StageDefinition stage)
    {
        List<Tilemap> maps = new List<Tilemap>();
        foreach (Tilemap map in stage.GetComponentsInChildren<Tilemap>(true))
        {
            if (map.name == "Walls" || map.name == "Wall") maps.Add(map);
        }
        return maps;
    }

    private static bool DoorOnWall(StageDefinition stage)
    {
        List<Tilemap> maps = WallMaps(stage);
        foreach (StageDoor door in stage.doors)
        {
            foreach (Transform block in door.doorBlocks)
            {
                if (block == null) continue;
                foreach (Tilemap map in maps)
                {
                    if (map.HasTile(map.WorldToCell(block.position))) return true;
                }
            }
        }
        return false;
    }

    private static void EraseWalls(StageDefinition stage)
    {
        foreach (Tilemap map in WallMaps(stage))
        {
            Undo.RegisterCompleteObjectUndo(map, "Erase Wall Tiles Under Doors");
            foreach (StageDoor door in stage.doors)
            {
                foreach (Transform block in door.doorBlocks)
                {
                    if (block != null) map.SetTile(map.WorldToCell(block.position), null);
                }
            }
            EditorUtility.SetDirty(map);
        }
    }
}
#endif
