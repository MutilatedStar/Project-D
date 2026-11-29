using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;
using Cainos.PixelArtTopDown_Basic;

/// <summary>
/// EFFECT 1 - depth shadows. Lower tiles that sit NEXT TO higher tiles get a shadow cast onto them, so a raised block, a wall or a
/// ledge looks like it stands above the floor beside it.
///
/// HOW IT WORKS
///   You list your height LEVELS from the lowest to the highest. Each level is just the Tilemaps that live at that height (for example
///   Level 0 = the floor Tilemaps, Level 1 = the Tilemaps of the first raised layer, Level 2 = the next one up).
///   Every tile of a lower level that has a higher tile next to it, on the side the light comes from, gets a soft shadow. A bigger drop
///   (two levels) throws a longer shadow. Tiles that have a higher tile ON TOP of them are skipped.
///   The shadow is one mesh per level, built once and again whenever a tile changes, the angle changes or a light ray moves.
///
/// ANGLE: by default it follows FakeDepthShadows' angle, so both effects always agree. Untick "Follow Global Angle" to use its own.
/// LIGHT RAYS: TopDownLightRay zones hide this shadow inside their area (smoothly, a quarter tile at a time).
///
/// SET UP
///   1. Put this on an empty object (for example "Depth Shadows"). Keep that object at scale 1.
///   2. Nothing to fill in if your Tilemaps are named Background, Middleground and Foreground: they are found by name (see "Level Names", lowest first).
///      Otherwise drag the Tilemaps of each level into "Levels", lowest first. You need at least two levels.
///   3. Press Play. Tune Shadow Length, Edge Shadow Color and Edge Falloff. Resolution 4 gives pixel steps of a quarter tile.
///   4. If the shadow hides under the floor or over your props, change Sorting Order Offset (it is drawn on the lower level's
///      Sorting Layer, above that level's Tilemaps).
/// </summary>
[DisallowMultipleComponent]
public class DepthEdgeShadows : MonoBehaviour
{
    [System.Serializable]
    public class HeightLevel
    {
        [Tooltip("Just a name for you.")]
        public string name = "Level";
        [Tooltip("Every Tilemap at this height.")]
        public Tilemap[] tilemaps;
    }

    [Header("Levels (lowest first)")]
    [Tooltip("OPTIONAL. Drag Tilemaps in by hand. Leave EMPTY to find them by name using Level Names below.")]
    [SerializeField] private HeightLevel[] levels = new HeightLevel[0];
    [Tooltip("Used when Levels is empty: every Tilemap whose NAME contains one of these is that level. Lowest first, so Background is the floor, Middleground stands above it and Foreground above that.")]
    [SerializeField] private string[] levelNames = { "Background", "Middleground", "Foreground" };

    [Header("Light")]
    [Tooltip("ON: use FakeDepthShadows' angle so both effects agree.")]
    [SerializeField] private bool followGlobalAngle = true;
    [Tooltip("The way shadows fall when Follow Global Angle is off or there is no FakeDepthShadows. 0 = right, 90 = up, -90 = down.")]
    [SerializeField, Range(-180f, 180f)] private float angle = -45f;

    [Header("Shadow")]
    [Tooltip("How far a shadow reaches onto the lower ground for ONE level of drop, in world units.")]
    [SerializeField, Min(0.05f)] private float shadowLength = 0.6f;
    [Tooltip("ON: a drop of two levels throws a shadow twice as long, three levels three times.")]
    [SerializeField] private bool longerForBiggerDrop = true;
    [SerializeField] private Color edgeShadowColor = new Color(0f, 0f, 0f, 0.75f);
    [Tooltip("1 = the shadow fades evenly away from the wall. Higher = dark at the wall and a quick fade.")]
    [SerializeField, Range(0.5f, 4f)] private float edgeFalloff = 0.8f;
    [Tooltip("Pieces per tile, each way. 4 = quarter-tile steps (suits pixel art), 8 = smoother.")]
    [SerializeField, Range(1, 8)] private int resolution = 4;

    [Header("Draw order")]
    [Tooltip("Added to the highest Order In Layer of the lower level's Tilemaps. The shadow is drawn on that level's Sorting Layer.")]
    [SerializeField] private int sortingOrderOffset = 1;

    [Header("Testing")]
    [Tooltip("Draws the shadows in bright pink so you can SEE whether they are being made and where they land. Untick when done.")]
    [SerializeField] private bool debugBrightShadows = false;

    [Header("Light rays")]
    [Tooltip("ON: TopDownLightRay zones hide this shadow.")]
    [SerializeField] private bool respectLightRays = true;
    [Tooltip("The shortest time between two rebuilds, so dragging the angle in the Inspector stays smooth.")]
    [SerializeField, Min(0.02f)] private float rebuildDelay = 0.1f;

    private readonly List<GameObject> built = new List<GameObject>();
    private readonly Dictionary<Tilemap, int> levelOf = new Dictionary<Tilemap, int>();
    private static Material sharedMaterial;

    private bool warnedLevels;
    private bool loggedBuild;
    private string lastWarning;
    private bool dirty = true;
    private float nextBuild;
    private float builtAngle = float.NaN;
    private int lightVersion = -1;
    private float settingsSig;

    // ------------------------------------------------------------ lifecycle

    private void OnEnable()
    {
        Tilemap.tilemapTileChanged += OnTileChanged;
        FloorManager.OnFloorChanged += OnFloorChanged;
        FloorManager.OnFloorRestarted += MarkDirty;
        dirty = true;
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= OnTileChanged;
        FloorManager.OnFloorChanged -= OnFloorChanged;
        FloorManager.OnFloorRestarted -= MarkDirty;
        ClearMeshes();
    }

    private void Update()
    {
        float a = CurrentAngle();
        if (float.IsNaN(builtAngle) || Mathf.Abs(Mathf.DeltaAngle(a, builtAngle)) > 0.05f) dirty = true;
        if (respectLightRays && TopDownLightRay.Version != lightVersion) dirty = true;

        float sig = shadowLength * 3.1f + edgeShadowColor.a * 5.3f + edgeFalloff * 7.1f + resolution * 11f + sortingOrderOffset * 13f +
                    (longerForBiggerDrop ? 17f : 0f) + (respectLightRays ? 19f : 0f);
        if (!Mathf.Approximately(sig, settingsSig))
        {
            settingsSig = sig;
            dirty = true;
        }

        if (dirty && Time.unscaledTime >= nextBuild) Rebuild();
    }

    private void OnTileChanged(Tilemap map, Tilemap.SyncTile[] tiles)
    {
        if (map != null && levelOf.ContainsKey(map)) dirty = true;
    }

    private void OnFloorChanged(int floor) { dirty = true; }
    private void MarkDirty() { dirty = true; }

    /// <summary>Rebuilds the shadows on the next frame (call it after you swap tiles in a way no event reports).</summary>
    public void Refresh() { dirty = true; }

    private float CurrentAngle()
    {
        if (followGlobalAngle && FakeDepthShadows.Current != null) return FakeDepthShadows.Current.Angle;
        return angle;
    }

    // ------------------------------------------------------------ building

    // The levels to use: the ones set by hand, or Tilemaps found by name.
    private HeightLevel[] ResolveLevels()
    {
        if (levels != null && levels.Length >= 2) return levels;

        // The TopDownLevelWorld already says which Tilemaps are on which level (lowest first): the shadows use the same list, so the
        // shadows, the player's jump and everything that falls always agree on what is higher.
        TopDownLevelWorld world = TopDownLevelWorld.Active;
        if (world != null && world.HasTilemaps && world.LevelCount >= 2)
        {
            HeightLevel[] fromWorld = new HeightLevel[world.LevelCount];
            for (int i = 0; i < fromWorld.Length; i++)
            {
                fromWorld[i] = new HeightLevel { name = world.LevelAt(i).name, tilemaps = world.TilemapsOf(i) };
            }
            return fromWorld;
        }

        if (levelNames == null || levelNames.Length < 2) return levels;

        Tilemap[] maps = FindObjectsByType<Tilemap>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        HeightLevel[] result = new HeightLevel[levelNames.Length];

        for (int i = 0; i < levelNames.Length; i++)
        {
            List<Tilemap> found = new List<Tilemap>();
            string wanted = levelNames[i];
            if (!string.IsNullOrEmpty(wanted))
            {
                for (int m = 0; m < maps.Length; m++)
                {
                    Tilemap tm = maps[m];
                    if (tm == null || tm.name.StartsWith("Fake Shadow Tilemap", System.StringComparison.Ordinal)) continue;
                    if (tm.name.IndexOf(wanted, System.StringComparison.OrdinalIgnoreCase) >= 0) found.Add(tm);
                }
            }

            if (found.Count == 0 && !warnedLevels)
            {
                warnedLevels = true;
                Debug.LogWarning("DepthEdgeShadows: no Tilemap with \"" + wanted + "\" in its name was found, so that level is empty. " +
                                 "Check Level Names, or drag the Tilemaps into Levels.", this);
            }

            result[i] = new HeightLevel { name = wanted, tilemaps = found.ToArray() };
        }
        return result;
    }

    private void Rebuild()
    {
        dirty = false;
        nextBuild = Time.unscaledTime + rebuildDelay;
        lightVersion = TopDownLightRay.Version;
        builtAngle = CurrentAngle();

        ClearMeshes();
        levelOf.Clear();

        HeightLevel[] use = ResolveLevels();
        if (use == null || use.Length < 2)
        {
            LogBuild("DepthEdgeShadows: needs at least two levels (fill in Levels or Level Names). No shadows were made.", true);
            return;
        }

        Grid grid = null;
        for (int i = 0; i < use.Length; i++)
        {
            if (use[i] == null || use[i].tilemaps == null) continue;
            for (int k = 0; k < use[i].tilemaps.Length; k++)
            {
                Tilemap tm = use[i].tilemaps[k];
                if (tm == null) continue;
                levelOf[tm] = i;
                if (grid == null) grid = tm.layoutGrid;
            }
        }
        if (grid == null)
        {
            LogBuild("DepthEdgeShadows: none of the level Tilemaps was found, so there is no Grid. No shadows were made.", true);
            return;
        }

        int n = use.Length;
        int totalQuads = 0;
        string levelInfo = "";

        // Which cells each level fills, and the HIGHEST level on every cell.
        HashSet<Vector3Int>[] occupied = new HashSet<Vector3Int>[n];
        Dictionary<Vector3Int, int> top = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < n; i++)
        {
            occupied[i] = Collect(use[i], grid);
            levelInfo += (use[i] != null ? use[i].name : "?") + ": " + occupied[i].Count + " tiles   ";
            foreach (Vector3Int c in occupied[i]) top[c] = i;   // later (higher) levels overwrite
        }

        float a = builtAngle * Mathf.Deg2Rad;
        Vector3 shadowDir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
        Vector3 toLight = -shadowDir;

        Vector3 origin = grid.CellToWorld(Vector3Int.zero);
        Vector3 ex = grid.CellToWorld(Vector3Int.right) - origin;
        Vector3 ey = grid.CellToWorld(Vector3Int.up) - origin;
        float cellMin = Mathf.Max(0.01f, Mathf.Min(ex.magnitude, ey.magnitude));
        int res = Mathf.Max(1, resolution);
        float step = cellMin / Mathf.Max(2, res);

        for (int i = 0; i < n - 1; i++)
        {
            int maxGap = longerForBiggerDrop ? (n - 1 - i) : 1;
            float maxReach = shadowLength * maxGap;
            int ring = Mathf.CeilToInt(maxReach / cellMin) + 1;   // how many tiles away a caster can be

            List<Vector3> verts = new List<Vector3>();
            List<Color32> cols = new List<Color32>();
            List<int> tris = new List<int>();

            GameObject go = new GameObject("Depth Edge Shadow (" + (use[i] != null ? use[i].name : i.ToString()) + ")");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Transform mt = go.transform;

            foreach (Vector3Int cell in occupied[i])
            {
                if (top[cell] != i) continue;   // something higher is on this tile: it hides the shadow anyway

                Vector3 min = grid.CellToWorld(cell);

                // Quick reject: nothing higher anywhere near this tile. Every neighbour is checked, so corners and wall ends work at any angle.
                if (!AnyHigherNear(top, cell, ring, i)) continue;

                for (int sy = 0; sy < res; sy++)
                {
                    for (int sx = 0; sx < res; sx++)
                    {
                        float fx0 = sx / (float)res, fx1 = (sx + 1) / (float)res;
                        float fy0 = sy / (float)res, fy1 = (sy + 1) / (float)res;
                        Vector3 p = min + ex * ((fx0 + fx1) * 0.5f) + ey * ((fy0 + fy1) * 0.5f);

                        float strength = ShadowAt(top, grid, p, toLight, step, maxReach, i);
                        if (strength <= 0f) continue;

                        float alpha = edgeShadowColor.a * strength;
                        if (respectLightRays) alpha *= 1f - TopDownLightRay.LightAt(p);
                        if (alpha < 0.004f) continue;

                        Color32 col = debugBrightShadows ? new Color(1f, 0f, 1f, 0.8f) : new Color(edgeShadowColor.r, edgeShadowColor.g, edgeShadowColor.b, alpha);
                        totalQuads++;
                        int baseIndex = verts.Count;
                        verts.Add(mt.InverseTransformPoint(min + ex * fx0 + ey * fy0));
                        verts.Add(mt.InverseTransformPoint(min + ex * fx1 + ey * fy0));
                        verts.Add(mt.InverseTransformPoint(min + ex * fx1 + ey * fy1));
                        verts.Add(mt.InverseTransformPoint(min + ex * fx0 + ey * fy1));
                        cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
                        tris.Add(baseIndex); tris.Add(baseIndex + 2); tris.Add(baseIndex + 1);
                        tris.Add(baseIndex); tris.Add(baseIndex + 3); tris.Add(baseIndex + 2);
                    }
                }
            }

            if (verts.Count == 0)
            {
                Destroy(go);
                continue;
            }

            Mesh mesh = new Mesh();
            mesh.name = "DepthEdgeShadow";
            mesh.indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

            int layerId, order;
            GetSorting(use[i], out layerId, out order);
            mr.sortingLayerID = layerId;
            mr.sortingOrder = order;

            FakeDepthShadows.Ignore(mr);
            built.Add(go);
        }

        if (totalQuads == 0)
        {
            LogBuild("DepthEdgeShadows: " + levelInfo + "-> no shadow was made. Either no lower tile has a higher tile next to it on the light side " +
                     "(try another Angle or a longer Shadow Length), or the Tilemaps are not on the same Grid.", true);
        }
        else
        {
            LogBuild("DepthEdgeShadows is running: " + levelInfo + "-> " + totalQuads + " shadow pieces on " + built.Count + " level(s).", false);
        }
    }

    // The "running" line is written once. A problem is written again only when it is a different problem.
    private void LogBuild(string message, bool warning)
    {
        if (warning)
        {
            if (message == lastWarning) return;
            lastWarning = message;
            Debug.LogWarning(message, this);
            return;
        }

        if (loggedBuild) return;
        loggedBuild = true;
        Debug.Log(message, this);
    }

    // How dark the shadow is at this point (0 = none): march towards the light and look for a higher tile.
    private float ShadowAt(Dictionary<Vector3Int, int> top, Grid grid, Vector3 p, Vector3 toLight, float step, float maxReach, int myLevel)
    {
        float best = 0f;
        for (float d = step; d <= maxReach + 0.0001f; d += step)
        {
            Vector3Int c = grid.WorldToCell(p + toLight * d);
            c.z = 0;
            int lvl;
            if (!top.TryGetValue(c, out lvl) || lvl <= myLevel) continue;

            float allowed = shadowLength * (longerForBiggerDrop ? (lvl - myLevel) : 1);
            if (d > allowed) continue;

            float t = d / allowed;
            float s = Mathf.Pow(1f - t, edgeFalloff);
            if (s > best) best = s;
        }
        return best;
    }

    private static bool AnyHigherNear(Dictionary<Vector3Int, int> top, Vector3Int cell, int ring, int myLevel)
    {
        for (int y = -ring; y <= ring; y++)
        {
            for (int x = -ring; x <= ring; x++)
            {
                int lvl;
                if (top.TryGetValue(cell + new Vector3Int(x, y, 0), out lvl) && lvl > myLevel) return true;
            }
        }
        return false;
    }

    private static HashSet<Vector3Int> Collect(HeightLevel level, Grid grid)
    {
        HashSet<Vector3Int> set = new HashSet<Vector3Int>();
        if (level == null || level.tilemaps == null) return set;

        for (int k = 0; k < level.tilemaps.Length; k++)
        {
            Tilemap tm = level.tilemaps[k];
            if (tm == null) continue;

            foreach (Vector3Int pos in tm.cellBounds.allPositionsWithin)
            {
                if (!tm.HasTile(pos)) continue;
                Vector3Int c = grid.WorldToCell(tm.GetCellCenterWorld(pos));
                c.z = 0;
                set.Add(c);
            }
        }
        return set;
    }

    private void GetSorting(HeightLevel level, out int layerId, out int order)
    {
        layerId = 0;
        order = 0;
        bool found = false;

        if (level != null && level.tilemaps != null)
        {
            for (int k = 0; k < level.tilemaps.Length; k++)
            {
                Tilemap tm = level.tilemaps[k];
                if (tm == null) continue;
                TilemapRenderer tr = tm.GetComponent<TilemapRenderer>();
                if (tr == null) continue;

                if (!found)
                {
                    layerId = tr.sortingLayerID;
                    order = tr.sortingOrder;
                    found = true;
                }
                else if (tr.sortingLayerID == layerId && tr.sortingOrder > order)
                {
                    order = tr.sortingOrder;
                }
            }
        }
        order += sortingOrderOffset;
    }

    private static Material GetMaterial()
    {
        if (sharedMaterial != null) return sharedMaterial;

        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (sh == null)
        {
            Debug.LogWarning("DepthEdgeShadows: could not find the Sprites/Default shader, so the shadows cannot be drawn.");
            return null;
        }

        sharedMaterial = new Material(sh);
        sharedMaterial.name = "DepthEdgeShadow (made)";
        sharedMaterial.hideFlags = HideFlags.HideAndDontSave;
        return sharedMaterial;
    }

    private void ClearMeshes()
    {
        for (int i = 0; i < built.Count; i++)
        {
            GameObject go = built[i];
            if (go == null) continue;

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
            Destroy(go);
        }
        built.Clear();
    }
}
