// Put this file in an "Editor" folder, e.g. Assets/Editor/FlattenWallTilemaps.cs
//
// What it does, for every room (every Grid that has both a "Wall" and a "Walls" tilemap):
//   1. Copies every tile from "Wall" into "Walls" (tile asset, color, rotation/scale matrix, flags).
//   2. Checks that each copied tile really landed in "Walls".
//   3. Deletes the old "Wall" GameObject.
//
// Menu:  Tools > Walls > Preview flatten (no changes)
//        Tools > Walls > Flatten Wall into Walls (all rooms)
//
// The whole run is a single undo step (Ctrl+Z). Open the scene first (Puzzle.unity).

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public static class FlattenWallTilemaps
{
    const string OldWallName = "Wall";
    const string NewWallName = "Walls";

    class RoomPair
    {
        public string room;
        public Tilemap wall;   // old layer, gets merged then deleted
        public Tilemap walls;  // layer that keeps everything
    }

    [MenuItem("Tools/Walls/Preview flatten (no changes)")]
    static void Preview() => Run(dryRun: true);

    [MenuItem("Tools/Walls/Flatten Wall into Walls (all rooms)")]
    static void Flatten() => Run(dryRun: false);

    static void Run(bool dryRun)
    {
        List<RoomPair> pairs = FindPairs();
        if (pairs.Count == 0)
        {
            Debug.LogWarning($"[FlattenWalls] No room with both a '{OldWallName}' and a '{NewWallName}' tilemap was found in the open scene(s).");
            return;
        }

        if (!dryRun)
        {
            bool go = EditorUtility.DisplayDialog(
                "Flatten walls",
                $"Merge '{OldWallName}' into '{NewWallName}' and delete the old '{OldWallName}' in {pairs.Count} room(s)?\n\nThis is one undo step (Ctrl+Z).",
                "Flatten", "Cancel");
            if (!go) return;
        }

        string tag = dryRun ? "[FlattenWalls PREVIEW] " : "[FlattenWalls] ";
        int totalMoved = 0, roomsDeleted = 0, roomsKept = 0;
        var touchedScenes = new HashSet<Scene>();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Flatten Wall into Walls");
        int undoGroup = Undo.GetCurrentGroup();

        foreach (RoomPair p in pairs)
        {
            // Collect everything to copy first.
            var changes = new List<TileChangeData>();
            var flags = new List<TileFlags>();
            int conflicts = 0;

            foreach (Vector3Int srcCell in p.wall.cellBounds.allPositionsWithin)
            {
                TileBase tile = p.wall.GetTile(srcCell);
                if (tile == null) continue;

                // Convert through world space so this stays correct even if the two
                // tilemaps ever have different offsets.
                Vector3Int dstCell = p.walls.WorldToCell(p.wall.GetCellCenterWorld(srcCell));

                if (p.walls.GetTile(dstCell) != null)
                {
                    conflicts++;   // never overwrite a tile that already exists in Walls
                    continue;
                }

                changes.Add(new TileChangeData(
                    dstCell, tile, p.wall.GetColor(srcCell), p.wall.GetTransformMatrix(srcCell)));
                flags.Add(p.wall.GetTileFlags(srcCell));
            }

            if (dryRun)
            {
                Debug.Log($"{tag}{p.room}: would move {changes.Count} tile(s) from '{OldWallName}' to '{NewWallName}'" +
                          (conflicts > 0 ? $" ({conflicts} cell(s) already occupied in '{NewWallName}', '{OldWallName}' would be kept)" : ", then delete the old Wall."));
                continue;
            }

            // Copy.
            Undo.RegisterCompleteObjectUndo(p.walls, "Flatten Wall into Walls");
            if (changes.Count > 0)
            {
                p.walls.SetTiles(changes.ToArray(), true);
                for (int i = 0; i < changes.Count; i++)
                    p.walls.SetTileFlags(changes[i].position, flags[i]);
                p.walls.CompressBounds();
                EditorUtility.SetDirty(p.walls);
            }

            // Verify before anything gets deleted.
            bool verified = true;
            foreach (TileChangeData c in changes)
            {
                if (p.walls.GetTile(c.position) != c.tile) { verified = false; break; }
            }

            // Only delete when nothing was left behind and nothing can be lost.
            bool safeToDelete = verified && conflicts == 0 &&
                                !PrefabUtility.IsPartOfPrefabInstance(p.wall.gameObject);

            if (safeToDelete)
            {
                Undo.DestroyObjectImmediate(p.wall.gameObject);
                roomsDeleted++;
                Debug.Log($"{tag}{p.room}: moved {changes.Count} tile(s) into '{NewWallName}' and deleted the old '{OldWallName}'.");
            }
            else
            {
                roomsKept++;
                string why = !verified ? "verification failed"
                           : conflicts > 0 ? $"{conflicts} cell(s) were already occupied in '{NewWallName}'"
                           : "it is part of a prefab instance (unpack it or edit the prefab)";
                Debug.LogWarning($"{tag}{p.room}: moved {changes.Count} tile(s) but KEPT the old '{OldWallName}' because {why}.", p.wall);
            }

            totalMoved += changes.Count;
            touchedScenes.Add(p.walls.gameObject.scene);
        }

        Undo.CollapseUndoOperations(undoGroup);

        if (dryRun) return;

        foreach (Scene s in touchedScenes)
            if (s.IsValid()) EditorSceneManager.MarkSceneDirty(s);

        Debug.Log($"{tag}Done. {totalMoved} tile(s) moved, {roomsDeleted} old '{OldWallName}' object(s) deleted, {roomsKept} kept. Save the scene (Ctrl+S).");
    }

    static List<RoomPair> FindPairs()
    {
        var result = new List<RoomPair>();

        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                // true = include inactive objects
                foreach (Tilemap wall in root.GetComponentsInChildren<Tilemap>(true))
                {
                    if (wall.gameObject.name != OldWallName) continue;

                    Transform grid = wall.transform.parent;
                    if (grid == null) continue;

                    Transform sibling = grid.Find(NewWallName);
                    Tilemap walls = sibling != null ? sibling.GetComponent<Tilemap>() : null;

                    string room = grid.parent != null ? grid.parent.name : grid.name;

                    if (walls == null)
                    {
                        Debug.LogWarning($"[FlattenWalls] {room}: has a '{OldWallName}' tilemap but no '{NewWallName}' tilemap next to it, skipped.", wall);
                        continue;
                    }

                    result.Add(new RoomPair { room = room, wall = wall, walls = walls });
                }
            }
        }

        return result;
    }
}
