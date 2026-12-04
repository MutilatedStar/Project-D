#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

/// <summary>
/// Polarity Shift > Build Rooms In Open Scene
///
/// Open the Puzzle scene (the one with the Stage Launcher), run this once, and it:
///   1. creates (or repairs) the five room objects under "Stages": Intake Bay, Cable Run, Pillar Hall, Live Wire Junction, Reactor Core. Each gets a Stage Definition
///      (Puzzle, in order, with its id, name and objective), a Polarity Room, and a "P1 Spawn" child at the robot's start tile;
///   2. offers to remove the old stage objects (any PVP arena, and the old dungeon test stage), because Polarity Shift is single player;
///   3. sets the Stage Launcher's Test Stage Id to Intake Bay, so pressing Play in this scene starts in Room 1;
///   4. makes sure the Mainmenu, LevelSelect and Puzzle scenes are in Build Settings;
///   5. saves the scene, which rebuilds the Stage Catalog the menus read.
/// It is safe to run again: it finds the rooms it already made and only fixes them. The rooms' contents (walls, crates, plates...) are NOT stored in the scene: each
/// room builds itself from its map in PolarityRoomLibrary when the game starts, so editing a map never needs this tool again.
///
/// Polarity Shift > Repaint Room Tilemaps repaints every room's floor and walls (the "Grid" child of each room object) from its map in PolarityRoomLibrary, using the
/// Tile assets in Tile Palette/Project D/Polarity Shift. Run it after you edit a map, or to put the painted tilemaps back. (Scene Tilemap edits made by hand are replaced.)
///
/// Polarity Shift > Check Open Scene reports missing scripts and anything the five rooms need that is not there.
/// </summary>
public static class PolarityRoomBuilder
{
    // Rooms sit far from the old dungeon and from each other (each room is at most 30 tiles wide).
    private const float RoomX = 400f;
    private const float RoomY = 400f;
    private const float RoomStep = 60f;

    private static readonly string[] RequiredScenes = { "Mainmenu", "LevelSelect", "Puzzle" };

    [MenuItem("Polarity Shift/Build Rooms In Open Scene")]
    public static void BuildRooms()
    {
        Scene scene = SceneManager.GetActiveScene();
        StageLauncher launcher = PolarityFind.First<StageLauncher>();
        if (launcher == null || launcher.gameObject.scene != scene)
        {
            EditorUtility.DisplayDialog("Polarity Shift", "Open the Puzzle scene first (the one with the Stage Launcher), then run this again.", "OK");
            return;
        }

        // ---- old stages
        List<StageDefinition> old = new List<StageDefinition>();
        StageDefinition[] every = Resources.FindObjectsOfTypeAll<StageDefinition>();
        for (int i = 0; i < every.Length; i++)
        {
            StageDefinition d = every[i];
            if (d == null || !d.gameObject.scene.IsValid() || d.gameObject.scene != scene) continue;
            if (d.GetComponent<PolarityRoom>() != null) continue;
            old.Add(d);
        }

        if (old.Count > 0)
        {
            StringBuilder names = new StringBuilder();
            for (int i = 0; i < old.Count; i++) names.Append("  - ").Append(old[i].Title).Append(old[i].mode == StageMode.Pvp ? "  (PVP arena)" : "  (puzzle stage)").Append('\n');

            bool remove = EditorUtility.DisplayDialog("Polarity Shift",
                "These stage objects are not Polarity Shift rooms:\n\n" + names +
                "\nPolarity Shift is single player with five rooms. Remove them from the scene?\n" +
                "(Only the Stage objects are deleted, not the dungeon around them. Ctrl+Z undoes it.)",
                "Remove them", "Keep them");

            if (remove)
            {
                for (int i = 0; i < old.Count; i++) Undo.DestroyObjectImmediate(old[i].gameObject);
            }
        }

        // ---- the five rooms
        Transform stagesRoot = FindOrCreateStagesRoot(scene);
        for (int n = 1; n <= PolarityRoomLibrary.Count; n++) BuildOne(stagesRoot, n);

        // ---- Stage Launcher test id: Play in this scene starts in Room 1
        SerializedObject so = new SerializedObject(launcher);
        SerializedProperty test = so.FindProperty("testStageId");
        if (test != null) { test.stringValue = PolarityRoomLibrary.StageIdFor(1); so.ApplyModifiedProperties(); }

        int added = EnsureBuildScenes();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);   // saving rebuilds the Stage Catalog (StageCatalogSync)

        EditorUtility.DisplayDialog("Polarity Shift",
            "The five rooms are in the scene and the Stage Catalog was rebuilt.\n" +
            (added > 0 ? "\n" + added + " scene(s) were added to Build Settings." : "") +
            "\n\nPress Play in this scene to start in Room 1, or start from the Main Menu scene.\n" +
            "Then run Polarity Shift > Check Open Scene for a health report.", "OK");
    }

    private static Transform FindOrCreateStagesRoot(Scene scene)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i].name == "Stages") return roots[i].transform;
        }
        GameObject go = new GameObject("Stages");
        Undo.RegisterCreatedObjectUndo(go, "Create Stages");
        return go.transform;
    }

    private static void BuildOne(Transform stagesRoot, int number)
    {
        PolarityRoomLayout layout = PolarityRoomLibrary.Get(number);

        // reuse the object if a room with this number already exists
        GameObject go = null;
        PolarityRoom[] rooms = stagesRoot.GetComponentsInChildren<PolarityRoom>(true);
        for (int i = 0; i < rooms.Length; i++)
        {
            SerializedObject r = new SerializedObject(rooms[i]);
            if (r.FindProperty("roomNumber").intValue == number) { go = rooms[i].gameObject; break; }
        }
        if (go == null)
        {
            go = new GameObject(layout.Name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + layout.Name);
            go.transform.SetParent(stagesRoot, false);
        }

        go.name = layout.Name;
        go.transform.position = new Vector3(RoomX + (number - 1) * RoomStep, RoomY, 0f);

        StageDefinition def = go.GetComponent<StageDefinition>();
        if (def == null) def = Undo.AddComponent<StageDefinition>(go);
        def.mode = StageMode.Puzzle;
        def.order = number;
        def.displayName = layout.Name;
        def.stageId = PolarityRoomLibrary.StageIdFor(number);
        def.description = layout.Objective;

        PolarityRoom room = go.GetComponent<PolarityRoom>();
        if (room == null) room = Undo.AddComponent<PolarityRoom>(go);
        SerializedObject ro = new SerializedObject(room);
        ro.FindProperty("roomNumber").intValue = number;
        ro.ApplyModifiedProperties();

        // P1 Spawn on the robot's start tile (the map's P)
        Vector2 start = StartTileWorld(layout, go.transform.position);
        Transform spawn = go.transform.Find("P1 Spawn");
        if (spawn == null)
        {
            GameObject sp = new GameObject("P1 Spawn");
            Undo.RegisterCreatedObjectUndo(sp, "Create spawn");
            sp.transform.SetParent(go.transform, false);
            spawn = sp.transform;
        }
        spawn.position = new Vector3(start.x, start.y, 0f);
        def.player1Spawn = spawn;
        def.player2Spawn = null;   // single player

        EditorUtility.SetDirty(def);
        EditorUtility.SetDirty(go);
    }

    private static Vector2 StartTileWorld(PolarityRoomLayout layout, Vector2 origin)
    {
        for (int y = 0; y < layout.Rows.Length; y++)
        {
            int x = layout.Rows[y].IndexOf('P');
            if (x >= 0) return origin + new Vector2(x + 0.5f, -(y + 0.5f));
        }
        return origin + new Vector2(1.5f, -1.5f);
    }

    private static int EnsureBuildScenes()
    {
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        int added = 0;
        for (int i = 0; i < RequiredScenes.Length; i++)
        {
            string name = RequiredScenes[i];
            bool present = false;
            for (int k = 0; k < scenes.Count; k++)
            {
                if (System.IO.Path.GetFileNameWithoutExtension(scenes[k].path) == name) { present = true; break; }
            }
            if (present) continue;

            string[] guids = AssetDatabase.FindAssets(name + " t:Scene");
            for (int g = 0; g < guids.Length; g++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[g]);
                if (System.IO.Path.GetFileNameWithoutExtension(path) != name) continue;
                scenes.Add(new EditorBuildSettingsScene(path, true));
                added++;
                break;
            }
        }
        if (added > 0) EditorBuildSettings.scenes = scenes.ToArray();
        return added;
    }


    // ------------------------------------------------------------ painting the rooms' floor and walls from their maps

    private const string TileFolder = "Assets/Tile Palette/Project D/Polarity Shift/";
    private static readonly System.Collections.Generic.HashSet<char> SolidChars = new System.Collections.Generic.HashSet<char>("#><^v1234".ToCharArray());

    [MenuItem("Polarity Shift/Repaint Room Tilemaps")]
    public static void RepaintTilemaps()
    {
        Scene scene = SceneManager.GetActiveScene();
        TileBase floorA = Load("PS_Floor_A"), floorB = Load("PS_Floor_B"), floorC = Load("PS_Floor_C");
        TileBase wallA = Load("PS_Wall_A"), wallB = Load("PS_Wall_B"), wallEdge = Load("PS_Wall_Edge");
        if (floorA == null || wallA == null || wallEdge == null)
        {
            EditorUtility.DisplayDialog("Polarity Shift", "The Tile assets were not found in " + TileFolder + " (PS_Floor_A, PS_Wall_A, PS_Wall_Edge ...).", "OK");
            return;
        }

        // the working sprite material named on PolarityTileSet (Material/MT Tileset); only if there is none, borrow the dungeon's tilemap material
        PolarityTileSet tileSet = Resources.Load<PolarityTileSet>(PolarityTileSet.ResourceName);
        Material material = tileSet != null ? tileSet.spriteMaterial : null;
        TilemapRenderer[] renderers = material != null ? new TilemapRenderer[0] : Resources.FindObjectsOfTypeAll<TilemapRenderer>();
        for (int i = 0; i < renderers.Length && material == null; i++)
        {
            if (renderers[i] != null && renderers[i].gameObject.scene == scene && renderers[i].GetComponentInParent<PolarityRoom>() == null) material = renderers[i].sharedMaterial;
        }

        PolarityRoom[] rooms = Resources.FindObjectsOfTypeAll<PolarityRoom>();
        int painted = 0;
        for (int r = 0; r < rooms.Length; r++)
        {
            PolarityRoom room = rooms[r];
            if (room == null || room.gameObject.scene != scene) continue;

            SerializedObject so = new SerializedObject(room);
            PolarityRoomLayout layout = PolarityRoomLibrary.Get(so.FindProperty("roomNumber").intValue);
            string[] rows = layout.Rows;
            int h = rows.Length, w = 0;
            for (int i = 0; i < h; i++) w = Mathf.Max(w, rows[i].Length);

            Transform grid = room.transform.Find("Grid");
            if (grid == null)
            {
                GameObject g = new GameObject("Grid");
                Undo.RegisterCreatedObjectUndo(g, "Create Grid");
                g.transform.SetParent(room.transform, false);
                grid = g.transform;
            }
            grid.localPosition = Vector3.zero;
            grid.localScale = new Vector3(6.25f, 6.25f, 6.25f);   // 0.16-unit cells x 6.25 = one world unit per map tile
            Grid gridComponent = grid.GetComponent<Grid>();
            if (gridComponent == null) gridComponent = Undo.AddComponent<Grid>(grid.gameObject);
            gridComponent.cellSize = new Vector3(0.16f, 0.16f, 0.16f);

            Tilemap floor = EnsureTilemap(grid, "Floor", -1869315837, -60, false, material);
            Tilemap walls = EnsureTilemap(grid, "Walls", 714069359, 0, true, material);
            floor.ClearAllTiles();
            walls.ClearAllTiles();

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    char c = At(rows, x, y);
                    Vector3Int cell = new Vector3Int(x, -y - 1, 0);
                    if (c == '#' || c == '>' || c == '<' || c == '^' || c == 'v')
                    {
                        if (!Exposed(rows, x, y)) continue;
                        bool lit = !SolidChars.Contains(At(rows, x, y - 1));
                        walls.SetTile(cell, lit ? wallEdge : (((x * 5 + y * 3) & 3) == 0 && wallB != null ? wallB : wallA));
                        continue;
                    }
                    int hash = (x * 7 + y * 13) & 7;
                    floor.SetTile(cell, hash == 0 && floorB != null ? floorB : hash == 1 && floorC != null ? floorC : floorA);
                }
            }
            floor.CompressBounds();
            walls.CompressBounds();
            EditorUtility.SetDirty(floor);
            EditorUtility.SetDirty(walls);
            painted++;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorUtility.DisplayDialog("Polarity Shift", painted + " room(s) repainted from their maps. Save the scene (Ctrl+S) to keep it.", "OK");
    }

    private static TileBase Load(string name)
    {
        return AssetDatabase.LoadAssetAtPath<TileBase>(TileFolder + name + ".asset");
    }

    private static Tilemap EnsureTilemap(Transform grid, string name, int layerId, int order, bool collider, Material material)
    {
        Transform t = grid.Find(name);
        if (t == null)
        {
            GameObject go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            go.transform.SetParent(grid, false);
            t = go.transform;
        }
        Tilemap tilemap = t.GetComponent<Tilemap>();
        if (tilemap == null) tilemap = Undo.AddComponent<Tilemap>(t.gameObject);
        TilemapRenderer renderer = t.GetComponent<TilemapRenderer>();
        if (renderer == null) renderer = Undo.AddComponent<TilemapRenderer>(t.gameObject);
        renderer.sortingLayerID = layerId;
        renderer.sortingOrder = order;
        if (material != null) renderer.sharedMaterial = material;
        if (collider && t.GetComponent<TilemapCollider2D>() == null) Undo.AddComponent<TilemapCollider2D>(t.gameObject);
        return tilemap;
    }

    private static char At(string[] rows, int x, int y)
    {
        if (y < 0 || y >= rows.Length || x < 0) return '#';
        return x < rows[y].Length ? rows[y][x] : '#';
    }

    private static bool Exposed(string[] rows, int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                if (!SolidChars.Contains(At(rows, x + dx, y + dy))) return true;
            }
        return false;
    }


    // ------------------------------------------------------------ rendering: finding and fixing pink

    // Materials that render pink in this project: no shader, a shader that does not compile for this pipeline, Unity's error shader,
    // and the URP lit sprite material ("Sprite-Lit-Default"), which is what turned the dungeon and the rooms pink here while the Cainos sprite shader drew fine.
    private static bool LooksBroken(Material m)
    {
        if (m == null || m.shader == null) return true;
        if (!m.shader.isSupported) return true;
        string n = m.shader.name;
        return n.Contains("InternalError") || n.Contains("Sprite-Lit-Default");
    }

    [MenuItem("Polarity Shift/Diagnose Rendering")]
    public static void DiagnoseRendering()
    {
        Scene scene = SceneManager.GetActiveScene();
        StringBuilder report = new StringBuilder();

        RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
        report.Append("Render pipeline: ").Append(pipeline != null ? pipeline.name + " (" + pipeline.GetType().Name + ")" : "none (built-in)").Append('\n');

        PolarityTileSet tileSet = Resources.Load<PolarityTileSet>(PolarityTileSet.ResourceName);
        report.Append("PolarityTileSet: ").Append(tileSet == null ? "MISSING" : "found").Append(", Sprite Material: ")
              .Append(tileSet != null && tileSet.spriteMaterial != null ? tileSet.spriteMaterial.name + " (shader " + tileSet.spriteMaterial.shader.name + ", supported: " + tileSet.spriteMaterial.shader.isSupported + ")" : "NOT SET (assign Material/MT Tileset)").Append("\n\n");

        Dictionary<Material, int> counts = new Dictionary<Material, int>();
        int noMaterial = 0;
        Renderer[] all = Resources.FindObjectsOfTypeAll<Renderer>();
        for (int i = 0; i < all.Length; i++)
        {
            Renderer r = all[i];
            if (r == null || r.gameObject.scene != scene || !(r is SpriteRenderer || r is TilemapRenderer)) continue;
            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0) { noMaterial++; continue; }
            for (int k = 0; k < mats.Length; k++)
            {
                if (mats[k] == null) { noMaterial++; continue; }
                int c; counts.TryGetValue(mats[k], out c); counts[mats[k]] = c + 1;
            }
        }

        int broken = 0;
        report.Append("Materials on sprites and tilemaps in '").Append(scene.name).Append("':\n");
        foreach (KeyValuePair<Material, int> kv in counts)
        {
            bool bad = LooksBroken(kv.Key);
            if (bad) broken += kv.Value;
            report.Append(bad ? "  PINK  " : "  ok    ").Append(kv.Value).Append(" x ").Append(kv.Key.name).Append("  [shader: ").Append(kv.Key.shader != null ? kv.Key.shader.name : "none")
                  .Append(kv.Key.shader != null && !kv.Key.shader.isSupported ? ", NOT SUPPORTED" : "").Append("]\n");
        }
        if (noMaterial > 0) report.Append("  ").Append(noMaterial).Append(" renderer slot(s) have no material at all\n");
        report.Append('\n').Append(broken + noMaterial == 0 ? "Nothing here should render pink." : (broken + noMaterial) + " renderer slot(s) will render pink. Run Polarity Shift > Fix Pink Materials In Open Scene.");

        Debug.Log("Polarity Shift rendering check:\n" + report);
        EditorUtility.DisplayDialog("Polarity Shift - rendering", report.ToString(), "OK");
    }

    [MenuItem("Polarity Shift/Fix Pink Materials In Open Scene")]
    public static void FixPinkMaterials()
    {
        Scene scene = SceneManager.GetActiveScene();
        PolarityTileSet tileSet = Resources.Load<PolarityTileSet>(PolarityTileSet.ResourceName);
        Material good = tileSet != null ? tileSet.spriteMaterial : null;
        if (good == null)
        {
            EditorUtility.DisplayDialog("Polarity Shift", "Assets/Resources/PolarityTileSet.asset has no Sprite Material. Select it and drag Material/MT Tileset onto that slot, then run this again.", "OK");
            return;
        }

        int fixedSlots = 0;
        Renderer[] all = Resources.FindObjectsOfTypeAll<Renderer>();
        for (int i = 0; i < all.Length; i++)
        {
            Renderer r = all[i];
            if (r == null || r.gameObject.scene != scene || !(r is SpriteRenderer || r is TilemapRenderer)) continue;
            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int k = 0; k < mats.Length; k++)
            {
                if (!LooksBroken(mats[k])) continue;
                mats[k] = good;
                changed = true;
                fixedSlots++;
            }
            if (!changed) continue;
            Undo.RecordObject(r, "Fix pink material");
            r.sharedMaterials = mats;
            EditorUtility.SetDirty(r);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorUtility.DisplayDialog("Polarity Shift", fixedSlots + " material slot(s) now use " + good.name + ". Save the scene (Ctrl+S) to keep it.", "OK");
    }

    // ------------------------------------------------------------ the checker

    [MenuItem("Polarity Shift/Check Open Scene")]
    public static void CheckScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        StringBuilder report = new StringBuilder();
        int problems = 0;

        // missing scripts
        int missing = 0;
        List<string> where = new List<string>();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++) CountMissing(roots[i], "", ref missing, where);
        if (missing > 0)
        {
            problems++;
            report.Append("MISSING SCRIPTS: ").Append(missing).Append(" component(s) point at a script that no longer matches (first ones: ");
            for (int i = 0; i < where.Count && i < 8; i++) report.Append(where[i]).Append(i < where.Count - 1 && i < 7 ? ", " : "");
            report.Append("). Run tools/remap_script_guids.py (see the testing report) or re-add those components.\n");
        }

        // rooms
        for (int n = 1; n <= PolarityRoomLibrary.Count; n++)
        {
            PolarityRoomLayout layout = PolarityRoomLibrary.Get(n);
            StageDefinition d = StageDefinition.Find(PolarityRoomLibrary.StageIdFor(n));
            if (d == null)
            {
                // StageDefinition.All only fills in play mode, so look through the scene as well
                StageDefinition[] every = Resources.FindObjectsOfTypeAll<StageDefinition>();
                for (int i = 0; i < every.Length && d == null; i++)
                {
                    if (every[i] != null && every[i].gameObject.scene == scene && every[i].Id == PolarityRoomLibrary.StageIdFor(n)) d = every[i];
                }
            }
            if (d == null) { problems++; report.Append("Room ").Append(n).Append(" (").Append(layout.Name).Append(") is not in this scene.\n"); continue; }
            if (d.GetComponent<PolarityRoom>() == null) { problems++; report.Append("Room ").Append(n).Append(" has no Polarity Room component.\n"); }
            if (d.player1Spawn == null) { problems++; report.Append("Room ").Append(n).Append(" has no P1 Spawn.\n"); }
            if (d.transform.Find("Grid/Floor") == null || d.transform.Find("Grid/Walls") == null) { problems++; report.Append("Room ").Append(n).Append(" has no painted Floor / Walls tilemaps (run Polarity Shift > Repaint Room Tilemaps; it still plays, drawing its own).\n"); }
            if (d.mode != StageMode.Puzzle) { problems++; report.Append("Room ").Append(n).Append(" is not set to Puzzle.\n"); }
        }

        // extra stages
        StageDefinition[] all = Resources.FindObjectsOfTypeAll<StageDefinition>();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null || all[i].gameObject.scene != scene) continue;
            if (all[i].GetComponent<PolarityRoom>() != null) continue;
            problems++;
            report.Append("Extra stage '").Append(all[i].Title).Append(all[i].mode == StageMode.Pvp ? "' is a PVP arena (the game is single player)." : "' is not one of the five rooms (Stage Select shows it as UNAVAILABLE).").Append('\n');
        }

        PolarityTileSet checkedSet = Resources.Load<PolarityTileSet>(PolarityTileSet.ResourceName);
        if (checkedSet == null) { problems++; report.Append("Assets/Resources/PolarityTileSet.asset is missing: room objects will draw as plain coloured shapes.\n"); }
        else if (checkedSet.spriteMaterial == null) { problems++; report.Append("PolarityTileSet has no Sprite Material: assign Material/MT Tileset or the rooms may render pink.\n"); }
        if (PolarityFind.First<StageLauncher>() == null) { problems++; report.Append("There is no Stage Launcher in this scene.\n"); }
        if (PolarityFind.First<FloorController>() == null) { problems++; report.Append("There is no Floor Controller in this scene (LevelResults needs it).\n"); }

        // build settings
        for (int i = 0; i < RequiredScenes.Length; i++)
        {
            bool found = false;
            for (int k = 0; k < EditorBuildSettings.scenes.Length; k++)
            {
                if (System.IO.Path.GetFileNameWithoutExtension(EditorBuildSettings.scenes[k].path) == RequiredScenes[i]) { found = true; break; }
            }
            if (!found) { problems++; report.Append("Scene '").Append(RequiredScenes[i]).Append("' is not in Build Settings.\n"); }
        }

        if (problems == 0) report.Append("Nothing wrong found: five rooms present, spawn points set, no missing scripts, scenes in Build Settings.");
        Debug.Log("Polarity Shift check of '" + scene.name + "':\n" + report);
        EditorUtility.DisplayDialog("Polarity Shift - check", report.ToString(), "OK");
    }

    private static void CountMissing(GameObject go, string path, ref int missing, List<string> where)
    {
        string here = path.Length == 0 ? go.name : path + "/" + go.name;
        int n = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        if (n > 0) { missing += n; where.Add(here + " x" + n); }
        for (int i = 0; i < go.transform.childCount; i++) CountMissing(go.transform.GetChild(i).gameObject, here, ref missing, where);
    }
}
#endif
