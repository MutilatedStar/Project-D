// Put this file in an "Editor" folder, e.g. Assets/Editor/FlattenForegroundTilemaps.cs
//
// What it does, for every room (every Grid that has a "Foreground" and a "Middleground" tilemap):
//   1. Copies every Foreground tile into Middleground (tile asset, color, rotation/scale matrix, flags).
//      If Middleground already has a tile in that cell, the Foreground tile REPLACES it.
//   2. If a "Background" tilemap has a tile in that same cell, that Background tile is deleted.
//   3. Checks that everything landed, then deletes the old "Foreground" GameObject.
//
// Menu:  Tools > Foreground > Preview flatten (no changes)
//        Tools > Foreground > Flatten Foreground into Middleground (all rooms)
//
// The whole run is a single undo step (Ctrl+Z). Open the scene first (Puzzle.unity).

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public static class FlattenForegroundTilemaps
{
    const string ForegroundName = "Foreground";
    const string MiddlegroundName = "Middleground";
    const string BackgroundName = "Background";

    class RoomSet
    {
        public string room;
        public Tilemap fg;          // gets merged, then deleted
        public Tilemap middle;      // receives the Foreground tiles
        public Tilemap background;  // optional; loses tiles hidden under Foreground
    }

    [MenuItem("Tools/Foreground/Preview flatten (no changes)")]
    static void Preview() => Run(dryRun: true);

    [MenuItem("Tools/Foreground/Flatten Foreground into Middleground (all rooms)")]
    static void Flatten() => Run(dryRun: false);

    static void Run(bool dryRun)
    {
        List<RoomSet> rooms = FindRooms();
        if (rooms.Count == 0)
        {
            Debug.LogWarning($"[FlattenForeground] No room with both a '{ForegroundName}' and a '{MiddlegroundName}' tilemap was found in the open scene(s).");
            return;
        }

        if (!dryRun)
        {
            bool go = EditorUtility.DisplayDialog(
                "Flatten foreground",
                $"Merge '{ForegroundName}' into '{MiddlegroundName}' in {rooms.Count} room(s)?\n\n" +
                $"- Foreground tiles replace any Middleground tile in the same cell\n" +
                $"- Background tiles under Foreground tiles are deleted\n" +
                $"- The old '{ForegroundName}' object is deleted\n\n" +
                "This is one undo step (Ctrl+Z).",
                "Flatten", "Cancel");
            if (!go) return;
        }

        string tag = dryRun ? "[FlattenForeground PREVIEW] " : "[FlattenForeground] ";

        ReportReferences(rooms, tag);

        int totalMoved = 0, totalReplaced = 0, totalBgCleared = 0, deleted = 0, kept = 0;
        var touchedScenes = new HashSet<Scene>();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Flatten Foreground into Middleground");
        int undoGroup = Undo.GetCurrentGroup();

        foreach (RoomSet r in rooms)
        {
            var changes = new List<TileChangeData>();
            var flags = new List<TileFlags>();
            var bgCells = new List<Vector3Int>();
            int replaced = 0;

            foreach (Vector3Int fgCell in r.fg.cellBounds.allPositionsWithin)
            {
                TileBase tile = r.fg.GetTile(fgCell);
                if (tile == null) continue;

                // Go through world space so this stays correct even if the tilemaps have different offsets.
                Vector3 world = r.fg.GetCellCenterWorld(fgCell);

                Vector3Int midCell = r.middle.WorldToCell(world);
                if (r.middle.GetTile(midCell) != null) replaced++;

                changes.Add(new TileChangeData(
                    midCell, tile, r.fg.GetColor(fgCell), r.fg.GetTransformMatrix(fgCell)));
                flags.Add(r.fg.GetTileFlags(fgCell));

                if (r.background != null)
                {
                    Vector3Int bgCell = r.background.WorldToCell(world);
                    if (r.background.GetTile(bgCell) != null) bgCells.Add(bgCell);
                }
            }

            if (dryRun)
            {
                Debug.Log($"{tag}{r.room}: would move {changes.Count} tile(s) into '{MiddlegroundName}' " +
                          $"({replaced} replacing existing Middleground tiles), delete {bgCells.Count} Background tile(s) underneath, " +
                          $"then delete the old '{ForegroundName}'.");
                totalMoved += changes.Count; totalReplaced += replaced; totalBgCleared += bgCells.Count;
                continue;
            }

            // Copy into Middleground (replaces whatever was there).
            Undo.RegisterCompleteObjectUndo(r.middle, "Flatten Foreground into Middleground");
            if (changes.Count > 0)
            {
                r.middle.SetTiles(changes.ToArray(), true);
                for (int i = 0; i < changes.Count; i++)
                    r.middle.SetTileFlags(changes[i].position, flags[i]);
                r.middle.CompressBounds();
                EditorUtility.SetDirty(r.middle);
            }

            // Remove the Background tiles that were hidden under Foreground.
            if (r.background != null && bgCells.Count > 0)
            {
                Undo.RegisterCompleteObjectUndo(r.background, "Flatten Foreground into Middleground");
                foreach (Vector3Int c in bgCells) r.background.SetTile(c, null);
                r.background.CompressBounds();
                EditorUtility.SetDirty(r.background);
            }

            // Verify before anything gets deleted.
            bool verified = true;
            foreach (TileChangeData c in changes)
                if (r.middle.GetTile(c.position) != c.tile) { verified = false; break; }
            if (verified)
                foreach (Vector3Int c in bgCells)
                    if (r.background.GetTile(c) != null) { verified = false; break; }

            bool hasChildren = r.fg.transform.childCount > 0;
            bool isPrefab = PrefabUtility.IsPartOfPrefabInstance(r.fg.gameObject);

            if (verified && !hasChildren && !isPrefab)
            {
                Undo.DestroyObjectImmediate(r.fg.gameObject);
                deleted++;
                Debug.Log($"{tag}{r.room}: moved {changes.Count} tile(s) into '{MiddlegroundName}' " +
                          $"({replaced} replaced), deleted {bgCells.Count} Background tile(s), deleted the old '{ForegroundName}'.");
            }
            else
            {
                kept++;
                string why = !verified ? "verification failed"
                           : hasChildren ? "it has child objects"
                           : "it is part of a prefab instance (unpack it or edit the prefab)";
                Debug.LogWarning($"{tag}{r.room}: tiles were merged but the old '{ForegroundName}' was KEPT because {why}.", r.fg);
            }

            totalMoved += changes.Count; totalReplaced += replaced; totalBgCleared += bgCells.Count;
            touchedScenes.Add(r.middle.gameObject.scene);
        }

        Undo.CollapseUndoOperations(undoGroup);

        if (dryRun)
        {
            Debug.Log($"{tag}Total: {totalMoved} tile(s) would move, {totalReplaced} Middleground tile(s) would be replaced, {totalBgCleared} Background tile(s) would be deleted.");
            return;
        }

        foreach (Scene s in touchedScenes)
            if (s.IsValid()) EditorSceneManager.MarkSceneDirty(s);

        Debug.Log($"{tag}Done. {totalMoved} tile(s) moved, {totalReplaced} Middleground tile(s) replaced, " +
                  $"{totalBgCleared} Background tile(s) deleted, {deleted} Foreground object(s) deleted, {kept} kept. Save the scene (Ctrl+S).");
    }

    // Logs every component that points at a Foreground object we are about to delete,
    // so nothing silently turns into a "Missing" reference.
    static void ReportReferences(List<RoomSet> rooms, string tag)
    {
        var doomed = new HashSet<UnityEngine.Object>();
        foreach (RoomSet r in rooms)
        {
            doomed.Add(r.fg.gameObject);
            foreach (Component c in r.fg.gameObject.GetComponents<Component>())
                if (c != null) doomed.Add(c);
        }

        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;

                    var so = new SerializedObject(mb);
                    SerializedProperty it = so.GetIterator();
                    int hits = 0;
                    while (it.Next(true))
                    {
                        if (it.propertyType == SerializedPropertyType.ObjectReference &&
                            it.objectReferenceValue != null &&
                            doomed.Contains(it.objectReferenceValue))
                            hits++;
                    }

                    if (hits > 0)
                        Debug.LogWarning($"{tag}Heads-up: {mb.GetType().Name} on '{mb.gameObject.name}' holds {hits} reference(s) " +
                                         $"to a '{ForegroundName}' object that will be deleted (they become empty entries).", mb);
                }
            }
        }
    }

    static List<RoomSet> FindRooms()
    {
        var result = new List<RoomSet>();

        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                // true = include inactive objects
                foreach (Tilemap fg in root.GetComponentsInChildren<Tilemap>(true))
                {
                    if (fg.gameObject.name != ForegroundName) continue;

                    Transform grid = fg.transform.parent;
                    if (grid == null) continue;

                    string room = grid.parent != null ? grid.parent.name : grid.name;

                    Transform midT = grid.Find(MiddlegroundName);
                    Tilemap middle = midT != null ? midT.GetComponent<Tilemap>() : null;
                    if (middle == null)
                    {
                        Debug.LogWarning($"[FlattenForeground] {room}: has a '{ForegroundName}' tilemap but no '{MiddlegroundName}' tilemap next to it, skipped.", fg);
                        continue;
                    }

                    Transform bgT = grid.Find(BackgroundName);
                    Tilemap background = bgT != null ? bgT.GetComponent<Tilemap>() : null;

                    result.Add(new RoomSet { room = room, fg = fg, middle = middle, background = background });
                }
            }
        }

        return result;
    }
}
