#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Polarity Shift > Fix Tile Layers. Editor only. Open the Puzzle scene, run it once, check the rooms, then save.
/// For EVERY stage that has a "Grid" child:
///   - moves the tiles named below to their layer (matched by tile name, or sprite name)
///   - moves everything left on "Floor" into "Background", then deletes "Floor"
///   - removes the collider from "Background" (the ground must never block the player)
///   - keeps crumbling planks (PsCellToggler) pointed at the layer their tiles moved to
/// Ctrl+Z undoes it. Running it twice changes nothing more.
/// </summary>
public static class PolarityTileLayerFix
{
    private const int Floor = 0, Back = 1, Middle = 2, Front = 3;
    private static readonly string[] LayerNames = { "Floor", "Background", "Middleground", "Foreground" };
    private const int GroundSortingOrder = -60;   // what Floor used: under the plates, hatch, charger and electric floor

    private static readonly Dictionary<string, int> Rules = new Dictionary<string, int>
    {
        { Key("L1 Middle Navy Block Alt"), Middle },
        { Key("L0 Ground Gray Block"), Middle },
        { Key("L1 Middle Navy Block"), Back },
        { Key("L0 Ground Dark Block"), Back },
        { Key("L2 Foreground Light Block Alt"), Front },
        { Key("L2 Foreground Light Block"), Front },
        { Key("L0 Ground Hazard Stripe"), Front },
    };

    private struct Painted
    {
        public TileBase tile;
        public Color color;
        public Matrix4x4 matrix;
        public TileFlags flags;
        public int from;
    }

    private static string Key(string name)
    {
        return name.ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "");
    }

    [MenuItem("Polarity Shift/Fix Tile Layers")]
    private static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Fix Tile Layers: stop Play mode first.");
            return;
        }

        StageDefinition[] stages = Object.FindObjectsByType<StageDefinition>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        HashSet<string> found = new HashSet<string>();
        StringBuilder report = new StringBuilder("Fix Tile Layers\n");
        int done = 0;

        foreach (StageDefinition stage in stages)
        {
            Transform grid = stage.transform.Find("Grid");
            if (grid == null) continue;
            if (Fix(stage, grid, found, report)) done++;
        }

        foreach (string key in Rules.Keys)
        {
            if (!found.Contains(key)) report.Append("NOT FOUND in any room: ").Append(key).Append('\n');
        }
        report.Append(done).Append(" room(s) processed. Check them, then save the scene.");
        Debug.Log(report.ToString());
    }

    private static bool Fix(StageDefinition stage, Transform grid, HashSet<string> found, StringBuilder report)
    {
        Tilemap[] maps = new Tilemap[4];
        for (int i = 0; i < 4; i++)
        {
            Transform child = grid.Find(LayerNames[i]);
            if (child != null) maps[i] = child.GetComponent<Tilemap>();
        }

        if (maps[Back] == null || maps[Middle] == null || maps[Front] == null)
        {
            report.Append(stage.name).Append(": skipped, it needs Background, Middleground and Foreground tilemaps.\n");
            return false;
        }

        // 1. Read every tile and decide its layer. Read bottom to top, so if two land on one cell the one that was on top wins.
        Dictionary<Vector3Int, Painted>[] result = new Dictionary<Vector3Int, Painted>[4];
        for (int i = 0; i < 4; i++) result[i] = new Dictionary<Vector3Int, Painted>();
        int moved = 0, covered = 0;

        for (int from = 0; from < 4; from++)
        {
            Tilemap map = maps[from];
            if (map == null) continue;

            foreach (Vector3Int cell in map.cellBounds.allPositionsWithin)
            {
                if (!map.HasTile(cell)) continue;

                Painted p = new Painted();
                p.tile = map.GetTile(cell);
                p.color = map.GetColor(cell);
                p.matrix = map.GetTransformMatrix(cell);
                p.flags = map.GetTileFlags(cell);
                p.from = from;

                int to = Target(map, cell, p.tile, from, found);
                if (to != from) moved++;
                if (result[to].ContainsKey(cell)) covered++;
                result[to][cell] = p;
            }
        }

        // 2. Crumbling planks and switching cells follow their tiles (before the tiles move).
        RetargetTogglers(stage, maps, result);

        // 3. Repaint.
        for (int i = 0; i < 4; i++)
        {
            if (maps[i] == null) continue;
            Undo.RegisterCompleteObjectUndo(maps[i], "Fix Tile Layers");
            maps[i].ClearAllTiles();
        }
        for (int i = Back; i <= Front; i++)
        {
            foreach (KeyValuePair<Vector3Int, Painted> pair in result[i])
            {
                maps[i].SetTile(pair.Key, pair.Value.tile);
                maps[i].SetTileFlags(pair.Key, TileFlags.None);
                maps[i].SetColor(pair.Key, pair.Value.color);
                maps[i].SetTransformMatrix(pair.Key, pair.Value.matrix);
                maps[i].SetTileFlags(pair.Key, pair.Value.flags);
            }
            EditorUtility.SetDirty(maps[i]);
        }

        // 4. Background is the ground: draw it where Floor was, and give it no collider.
        TilemapRenderer renderer = maps[Back].GetComponent<TilemapRenderer>();
        if (renderer != null)
        {
            Undo.RecordObject(renderer, "Fix Tile Layers");
            renderer.sortingOrder = GroundSortingOrder;
        }
        GameObject ground = maps[Back].gameObject;
        Remove(ground.GetComponent<CompositeCollider2D>());
        Remove(ground.GetComponent<TilemapCollider2D>());
        Remove(ground.GetComponent<Rigidbody2D>());

        if (maps[Floor] != null) Undo.DestroyObjectImmediate(maps[Floor].gameObject);

        // 5. Say if something solid sits on the spawn.
        if (stage.player1Spawn != null)
        {
            foreach (Tilemap map in grid.GetComponentsInChildren<Tilemap>())
            {
                if (map == maps[Back] || map.GetComponent<TilemapCollider2D>() == null) continue;
                if (map.HasTile(map.WorldToCell(stage.player1Spawn.position)))
                {
                    report.Append(stage.name).Append(": the P1 Spawn is on a solid '").Append(map.name).Append("' tile. Move the spawn or erase that tile.\n");
                }
            }
        }

        report.Append(stage.name).Append(": ").Append(moved).Append(" tiles moved, ").Append(covered).Append(" hidden duplicates removed.\n");
        EditorSceneManager.MarkSceneDirty(stage.gameObject.scene);
        return true;
    }

    private static int Target(Tilemap map, Vector3Int cell, TileBase tile, int from, HashSet<string> found)
    {
        int to;
        string key = Key(tile.name);
        if (!Rules.TryGetValue(key, out to))
        {
            Sprite sprite = map.GetSprite(cell);
            key = sprite != null ? Key(sprite.name) : "";
            if (!Rules.TryGetValue(key, out to)) return from == Floor ? Back : from;
        }
        found.Add(key);
        return to;
    }

    private static void RetargetTogglers(StageDefinition stage, Tilemap[] maps, Dictionary<Vector3Int, Painted>[] result)
    {
        foreach (PsCellToggler toggler in stage.GetComponentsInChildren<PsCellToggler>(true))
        {
            SerializedObject so = new SerializedObject(toggler);
            Tilemap source = so.FindProperty("tilemap").objectReferenceValue as Tilemap;
            int from = System.Array.IndexOf(maps, source);
            if (source == null || from < 0) continue;

            SerializedProperty cells = so.FindProperty("cells");
            Dictionary<int, List<Vector3Int>> groups = new Dictionary<int, List<Vector3Int>>();

            for (int c = 0; c < cells.arraySize; c++)
            {
                Vector3Int cell = cells.GetArrayElementAtIndex(c).vector3IntValue;
                for (int to = Back; to <= Front; to++)
                {
                    Painted p;
                    if (!result[to].TryGetValue(cell, out p) || p.from != from) continue;
                    if (!groups.ContainsKey(to)) groups.Add(to, new List<Vector3Int>());
                    groups[to].Add(cell);
                    break;
                }
            }

            // One toggler works on one tilemap, so tiles that split across layers need a copy each.
            bool first = true;
            foreach (KeyValuePair<int, List<Vector3Int>> group in groups)
            {
                PsCellToggler target = toggler;
                if (!first)
                {
                    GameObject copy = Object.Instantiate(toggler.gameObject, toggler.transform.parent);
                    copy.name = toggler.name + " " + LayerNames[group.Key];
                    Undo.RegisterCreatedObjectUndo(copy, "Fix Tile Layers");
                    target = copy.GetComponent<PsCellToggler>();
                }
                first = false;
                Point(target, maps[group.Key], group.Value);
            }
        }
    }

    private static void Point(PsCellToggler toggler, Tilemap map, List<Vector3Int> list)
    {
        SerializedObject so = new SerializedObject(toggler);
        so.FindProperty("tilemap").objectReferenceValue = map;
        SerializedProperty cells = so.FindProperty("cells");
        cells.arraySize = list.Count;
        for (int i = 0; i < list.Count; i++) cells.GetArrayElementAtIndex(i).vector3IntValue = list[i];
        so.ApplyModifiedProperties();
    }

    private static void Remove(Component part)
    {
        if (part != null) Undo.DestroyObjectImmediate(part);
    }
}
#endif
