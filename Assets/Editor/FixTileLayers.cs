// Assets/Editor/FixTileLayers.cs
//
// Re-layers tiles by name in every level Grid of the open scene.
//
//   Middleground : L1 Middle Navy Block Alt, L0 Ground Gray Block
//   Background   : L1 Middle Navy Block,     L0 Ground Dark Block
//   Foreground   : L2 Foreground Light Block Alt, L2 Foreground Light Block,
//                  L0 Ground Hazard Stripe
//   Floor        : emptied. Anything with no rule above goes to Background.
//
// Menu:   Tools > Tile Layers > Preview (Dry Run)   -> logs what would change
//         Tools > Tile Layers > Apply to Open Scene -> does it (Ctrl+Z works)
// Batch:  Unity -batchmode -quit -projectPath <proj> \
//               -executeMethod TileLayerFixer.RunBatch -scenePath Assets/Scenes/Puzzle.unity
//
// Tile names come from the Tile asset name (the sprite name is checked as a fallback).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public static class TileLayerFixer
{
    enum Layer { Background, Middleground, Foreground }

    // ---- Config ---------------------------------------------------------------------------
    static readonly Dictionary<string, Layer> Rules =
        new Dictionary<string, Layer>(StringComparer.OrdinalIgnoreCase)
        {
            { "L1 Middle Navy Block Alt",        Layer.Middleground },
            { "L0 Ground Gray Block",            Layer.Middleground },
            { "L1 Middle Navy Block",            Layer.Background   },
            { "L0 Ground Dark Block",            Layer.Background   },
            { "L2 Foreground Light Block Alt",   Layer.Foreground   },
            { "L2 Foreground Light Block",       Layer.Foreground   },
            { "L0 Ground Hazard Stripe",         Layer.Foreground   },
        };

    const string FloorName = "Floor";
    const string BackgroundName = "Background";
    const string MiddlegroundName = "Middleground";
    const string ForegroundName = "Foreground";

    // Delete the Floor tilemap object once it's empty. Off by default: other scripts may Find() it.
    static readonly bool DeleteEmptyFloor = false;

    // ---- Entry points ---------------------------------------------------------------------
    [MenuItem("Tools/Tile Layers/Preview (Dry Run)")]
    static void Preview() => Run(apply: false);

    [MenuItem("Tools/Tile Layers/Apply to Open Scene")]
    static void Apply() => Run(apply: true);

    public static void RunBatch()
    {
        string scenePath = GetArg("-scenePath");
        if (!string.IsNullOrEmpty(scenePath))
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

        Run(apply: true);
        EditorSceneManager.SaveOpenScenes();
    }

    static string GetArg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == name) return args[i + 1];
        return null;
    }

    // ---- Core -----------------------------------------------------------------------------
    class Entry
    {
        public Tilemap Cur, Want, Final;
        public TileBase Tile;
        public Matrix4x4 Matrix;
        public Color Color;
        public bool FromFloor, Dropped;
    }

    class Level
    {
        public string Name;
        public Tilemap Floor, Background, Middleground, Foreground;

        public Tilemap Target(Layer l) =>
            l == Layer.Background ? Background :
            l == Layer.Middleground ? Middleground : Foreground;
    }

    static void Run(bool apply)
    {
        if (EditorApplication.isPlaying) { Debug.LogError("Tile Layers: exit Play mode first."); return; }

        var scene = SceneManager.GetActiveScene();
        var protectedCells = CollectToggleCells(scene);
        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var log = new StringBuilder();
        log.AppendLine(apply ? "Tile Layers: APPLY" : "Tile Layers: DRY RUN (nothing changed)");

        int levels = 0, moved = 0, dropped = 0, left = 0;
        var touched = new HashSet<Tilemap>();

        foreach (var grid in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Grid>(true)))
        {
            var lv = FindLevel(grid);
            if (lv == null) continue;
            levels++;

            var counts = new SortedDictionary<string, int>();
            var leftLines = new List<string>();

            // Warn about rule tiles sitting on gameplay tilemaps we deliberately don't touch.
            WarnOnUntouchedMaps(grid, lv, matched, log);

            // Build one entry per (cell, tilemap) over the four layered tilemaps.
            var byCell = new Dictionary<Vector3Int, List<Entry>>();
            foreach (var src in new[] { lv.Background, lv.Middleground, lv.Foreground, lv.Floor })
            {
                if (src == null) continue;
                bool isFloor = src == lv.Floor;

                foreach (var cell in src.cellBounds.allPositionsWithin)
                {
                    var tile = src.GetTile(cell);
                    if (tile == null) continue;

                    Tilemap want = src;
                    bool wantsMove = false;
                    if (TryRoute(tile, out var layer))
                    {
                        matched.Add(RuleName(tile));
                        var t = lv.Target(layer);
                        if (t != null) { want = t; wantsMove = want != src; }
                    }
                    else if (isFloor && lv.Background != null)
                    {
                        want = lv.Background; wantsMove = true;
                    }

                    // Crumbling / toggling cells must stay on the tilemap their script targets.
                    if (wantsMove && protectedCells.Contains((src, cell)))
                    {
                        counts.Increment($"KEPT (used by PsCellToggler): {tile.name} on {src.name}");
                        want = src;
                    }

                    if (!byCell.TryGetValue(cell, out var list)) byCell[cell] = list = new List<Entry>(4);
                    list.Add(new Entry
                    {
                        Cur = src, Want = want, Final = want, Tile = tile, FromFloor = isFloor,
                        Matrix = src.GetTransformMatrix(cell), Color = src.GetColor(cell)
                    });
                }
            }

            foreach (var kv in byCell)
            {
                var cell = kv.Key;
                var es = kv.Value;
                Resolve(es);

                foreach (var e in es)
                {
                    if (e.Dropped)
                    {
                        dropped++;
                        counts.Increment($"{e.Tile.name}: {e.Cur.name} -> removed (cell already covered)");
                    }
                    else if (e.Final != e.Cur)
                    {
                        moved++;
                        counts.Increment($"{e.Tile.name}: {e.Cur.name} -> {e.Final.name}");
                    }
                    else if (e.Want != e.Cur)
                    {
                        left++;
                        leftLines.Add($"    {cell}: {e.Tile.name} stays on {e.Cur.name} (target {e.Want.name} already has a different tile there)");
                    }
                }

                if (!apply) continue;

                foreach (var e in es)
                    if (e.Dropped || e.Final != e.Cur)
                    {
                        if (touched.Add(e.Cur)) Undo.RecordObject(e.Cur, "Fix Tile Layers");
                        e.Cur.SetTile(cell, null);
                    }

                foreach (var e in es)
                    if (!e.Dropped && e.Final != e.Cur)
                    {
                        if (touched.Add(e.Final)) Undo.RecordObject(e.Final, "Fix Tile Layers");
                        e.Final.SetTile(cell, e.Tile);
                        e.Final.SetTileFlags(cell, TileFlags.None);
                        e.Final.SetTransformMatrix(cell, e.Matrix);
                        e.Final.SetColor(cell, e.Color);
                    }
            }

            log.AppendLine($"\n[{lv.Name}]");
            if (counts.Count == 0 && leftLines.Count == 0) log.AppendLine("  nothing to change");
            foreach (var kv in counts) log.AppendLine($"  {kv.Value,5} x {kv.Key}");
            foreach (var l in leftLines.Take(20)) log.AppendLine(l);
            if (leftLines.Count > 20) log.AppendLine($"    ...and {leftLines.Count - 20} more");

            if (apply && DeleteEmptyFloor && lv.Floor != null && lv.Floor.GetUsedTilesCount() == 0)
            {
                Undo.DestroyObjectImmediate(lv.Floor.gameObject);
                log.AppendLine("  Floor object deleted (empty)");
            }
        }

        if (apply)
        {
            foreach (var t in touched) if (t != null) t.CompressBounds();
            if (touched.Count > 0) EditorSceneManager.MarkSceneDirty(scene);
        }

        var unmatched = Rules.Keys.Where(k => !matched.Contains(k)).ToList();
        if (unmatched.Count > 0)
            log.AppendLine($"\nRule names that matched no tile (typo, or none in this scene): {string.Join(", ", unmatched)}");

        log.AppendLine($"\n{levels} level(s): {moved} tile(s) moved, {dropped} redundant tile(s) removed, {left} left in place because of a conflict.");
        Debug.Log(log.ToString());
    }

    // Decide the final tilemap for every tile at one cell. Tiles that already sit where they
    // belong always win; Floor tiles lose any conflict (they render under everything anyway).
    static void Resolve(List<Entry> es)
    {
        bool changed;
        do
        {
            changed = false;
            foreach (var grp in es.Where(e => !e.Dropped).GroupBy(e => e.Final).Where(g => g.Count() > 1).ToList())
            {
                var list = grp.ToList();
                var winner = list.FirstOrDefault(e => e.Cur == e.Final)
                          ?? list.FirstOrDefault(e => !e.FromFloor)
                          ?? list[0];

                foreach (var e in list)
                {
                    if (e == winner) continue;
                    if (e.Tile == winner.Tile || e.FromFloor) e.Dropped = true; // duplicate, or hidden floor tile
                    else e.Final = e.Cur;                                       // real conflict: leave it be
                    changed = true;
                }
            }
        } while (changed);
    }

    // ---- Helpers --------------------------------------------------------------------------
    static Level FindLevel(Grid grid)
    {
        var lv = new Level
        {
            Name = grid.transform.parent != null ? grid.transform.parent.name : grid.name + " (root)",
            Floor = GetMap(grid, FloorName), Background = GetMap(grid, BackgroundName),
            Middleground = GetMap(grid, MiddlegroundName), Foreground = GetMap(grid, ForegroundName),
        };
        return (lv.Background || lv.Middleground || lv.Foreground) ? lv : null;
    }

    static Tilemap GetMap(Grid grid, string childName)
    {
        var child = grid.transform.Find(childName);
        return child != null ? child.GetComponent<Tilemap>() : null;
    }

    static bool TryRoute(TileBase tile, out Layer layer)
    {
        if (Rules.TryGetValue(tile.name, out layer)) return true;
        if (tile is Tile t && t.sprite != null && Rules.TryGetValue(t.sprite.name, out layer)) return true;
        layer = Layer.Background;
        return false;
    }

    static string RuleName(TileBase tile) =>
        Rules.ContainsKey(tile.name) ? tile.name : ((Tile)tile).sprite.name;

    static void WarnOnUntouchedMaps(Grid grid, Level lv, HashSet<string> matched, StringBuilder log)
    {
        var layered = new HashSet<Tilemap> { lv.Floor, lv.Background, lv.Middleground, lv.Foreground };
        foreach (var tm in grid.GetComponentsInChildren<Tilemap>(true))
        {
            if (layered.Contains(tm) || tm.GetUsedTilesCount() == 0) continue;
            var seen = new HashSet<string>();
            foreach (var cell in tm.cellBounds.allPositionsWithin)
            {
                var tile = tm.GetTile(cell);
                if (tile != null && TryRoute(tile, out _) && seen.Add(tile.name))
                {
                    matched.Add(RuleName(tile));
                    log.AppendLine($"  note [{lv.Name}]: '{tile.name}' found on '{tm.name}', which this script doesn't touch");
                }
            }
        }
    }

    // (tilemap, cell) pairs that a PsCellToggler targets. Read through SerializedObject so this
    // file doesn't depend on that class's exact C# declaration.
    static HashSet<(Tilemap, Vector3Int)> CollectToggleCells(Scene scene)
    {
        var set = new HashSet<(Tilemap, Vector3Int)>();
        foreach (var mb in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)))
        {
            if (mb == null || mb.GetType().Name != "PsCellToggler") continue;
            var so = new SerializedObject(mb);
            var tm = so.FindProperty("tilemap")?.objectReferenceValue as Tilemap;
            var cells = so.FindProperty("cells");
            if (tm == null || cells == null || !cells.isArray) continue;
            for (int i = 0; i < cells.arraySize; i++)
                set.Add((tm, cells.GetArrayElementAtIndex(i).vector3IntValue));
        }
        return set;
    }

    static void Increment(this SortedDictionary<string, int> d, string key)
    {
        d.TryGetValue(key, out int n);
        d[key] = n + 1;
    }
}
