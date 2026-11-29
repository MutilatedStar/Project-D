using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;
using Cainos.PixelArtTopDown_Basic;

/// <summary>
/// EFFECT 2 - fake 3D. Everything in the scene throws a soft drop shadow in ONE direction you choose with the ANGLE slider: every
/// Tilemap (walls, props, and also the tiles drawn ABOVE the player, like roofs and tree tops) and every sprite (players, foes,
/// crates, pickups). Each thing is shadowed by a dark copy of itself, moved along the angle and drawn just under it, so it looks lifted
/// off the ground.
///
/// HEIGHT: the further a Sorting Layer is "up", the further its shadow lands. Give each Sorting Layer a height in "Layer Heights"
/// (1 = the normal distance, 2 = twice as far, 0 = no shadow at all, use that for the ground). Unlisted layers use Default Height.
/// A layer ABOVE the player throws its shadow onto the player, which is exactly what makes a roof or a branch feel like it is overhead.
///
/// ANGLE: 0 = shadows fall to the right, 90 = up, 180 = left, -90 = down. Drag the Angle slider while playing to see it. DepthEdgeShadows
/// and the light rays follow this angle too. From your own code: FakeDepthShadows.Current.SetAngle(30f);
///
/// JUMPING: the player's raised jump sprite (TopDownJump) keeps its shadow on the ground and the shadow slides further away the higher
/// the jump goes (Jump Shadow Spread).
///
/// LIGHT RAYS: TopDownLightRay zones hide these shadows. Tile shadows fade a tile at a time, sprite shadows fade as the sprite walks in.
///
/// SET UP
///   1. Put this on an empty object (for example "Fake Depth Shadows"). Keep it at scale 1, at the world origin.
///   2. Press Play. Everything that is not on a height-0 layer now has a shadow. Drag Angle and Length until it looks right.
///   3. Tilemap heights are set BY NAME in "Tilemap Heights": Background = 0 (the ground, no shadow), Middleground = 1, Foreground = 2. Change the
///      names to match yours. Tilemaps that match no name fall back to "Layer Heights" (by Sorting Layer), then to Default Height.
///   4. If something should not throw a shadow, add part of its name to "Ignore Names" or put it on a physics layer in "Ignore Physics Layers".
///
/// Tile shadows are made from copies of your tiles that are renamed "FakeShadow" (lava, water and spike tiles are skipped), so the
/// hazard scripts never read them. Shadows of two things that overlap add up, so keep the opacity modest.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(150)]
public class FakeDepthShadows : MonoBehaviour
{
    public static FakeDepthShadows Current { get; private set; }

    private static readonly HashSet<Renderer> ignored = new HashSet<Renderer>();

    /// <summary>Tell the shadows never to copy this renderer (your own effects, light overlays...).</summary>
    public static void Ignore(Renderer r)
    {
        if (r != null) ignored.Add(r);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Current = null;
        ignored.Clear();
    }

    [Serializable]
    public class LayerHeight
    {
        [Tooltip("Sorting Layer NAME (Project Settings > Tags and Layers).")]
        public string sortingLayer;
        [Tooltip("TILEMAPS on this layer: how tall they stand above the layer below. 0 = no shadow (the ground). 1 = normal. 2 = the shadow lands twice as far away.")]
        [Min(0f)] public float height = 1f;
        [Tooltip("SPRITES on this layer (players, foes, crates...): how far their shadow lands. A sprite standing on a raised layer is still only about 1 high, so leave this at 1 even on the ground layer.")]
        [Min(0f)] public float spriteHeight = 1f;
    }

    [Serializable]
    public class TilemapHeight
    {
        [Tooltip("Any Tilemap whose NAME contains this (capitals do not matter), e.g. Background, Middleground, Foreground.")]
        public string nameContains;
        [Tooltip("How tall that Tilemap stands: 0 = no shadow (the ground), 1 = normal, 2 = its shadow lands twice as far away.")]
        [Min(0f)] public float height = 1f;
    }

    // ------------------------------------------------------------ inspector

    [Header("Angle and size")]
    [Tooltip("The way shadows fall. 0 = right, 90 = up, 180 = left, -90 = down. Change it while playing.")]
    [SerializeField, Range(-180f, 180f)] private float angle = -45f;
    [Tooltip("How far the shadow of a height-1 thing lands from it, in world units.")]
    [SerializeField, Min(0f)] private float length = 0.25f;
    [Tooltip("Black with a see-through alpha looks best.")]
    [SerializeField] private Color shadowColor = new Color(0f, 0f, 0f, 0.35f);
    [Tooltip("The color of TILE shadows (only used when Include Tilemaps is ticked). Sprites use Shadow Color.")]
    [SerializeField] private Color tileShadowColor = new Color(0f, 0f, 0f, 0.65f);

    [Header("What throws a shadow")]
    [SerializeField] private bool includeTilemaps = false;
    [SerializeField] private bool includeSprites = true;
    [Tooltip("BY TILEMAP NAME, checked first. The first entry whose name is found in a Tilemap's name sets that Tilemap's height. Lowest ground = 0.")]
    [SerializeField] private TilemapHeight[] tilemapHeights =
    {
        new TilemapHeight { nameContains = "Background", height = 0f },
        new TilemapHeight { nameContains = "Middleground", height = 1f },
        new TilemapHeight { nameContains = "Foreground", height = 2f }
    };
    [Tooltip("Height of each Sorting Layer, one for its Tilemaps and one for its sprites. A Tilemap height of 0 = that layer's tiles throw no shadow (use it for the lowest, ground layer).")]
    [SerializeField] private LayerHeight[] layerHeights = new LayerHeight[0];
    [Tooltip("Tilemap height of every Sorting Layer that is not listed above.")]
    [SerializeField, Min(0f)] private float defaultHeight = 1f;
    [Tooltip("Sprite height of every Sorting Layer that is not listed above.")]
    [SerializeField, Min(0f)] private float defaultSpriteHeight = 1f;
    [Tooltip("Anything whose name contains one of these is left alone. Capitals do not matter.")]
    [SerializeField] private string[] ignoreNames = { "Fake Shadow", "JumpShadow", "Light Ray Visual", "Glow" };
    [Tooltip("Objects on these physics layers are left alone.")]
    [SerializeField] private LayerMask ignorePhysicsLayers = 0;
    [Tooltip("Tiles whose tile or sprite name contains one of these get no shadow (animated hazards).")]
    [SerializeField] private string[] skipTileNames = { "lava", "water", "spike" };

    [Header("Draw order")]
    [Tooltip("Added to the Order In Layer of the thing the shadow belongs to. -1 = just under it.")]
    [SerializeField] private int shadowOrderOffset = -1;

    [Header("Sprite shadows")]
    [Tooltip("ON: a sprite's shadow starts at its feet and stretches along the angle. OFF: a shifted copy (looks like it floats).")]
    [SerializeField] private bool anchorAtFeet = true;
    [Tooltip("Shadow length compared with the sprite's own height. 0.6 = a bit more than half.")]
    [SerializeField, Range(0.1f, 2f)] private float stretch = 0.6f;
    [Tooltip("Stops the shadow collapsing into a line when the angle is near 0 or 180.")]
    [SerializeField, Range(0.05f, 0.6f)] private float minThickness = 0.25f;
    [Tooltip("Raise this (world units) if shadows start below the feet because the sprite has empty pixels at the bottom.")]
    [SerializeField] private float feetOffset = 0f;

    [Header("Jumping")]
    [Tooltip("How much further a jumping player's shadow slides for every world unit of jump height. 0 = it stays put.")]
    [SerializeField, Min(0f)] private float jumpShadowSpread = 1f;

    [Header("Light rays")]
    [Tooltip("ON: TopDownLightRay zones hide these shadows.")]
    [SerializeField] private bool respectLightRays = true;

    [Header("Testing")]
    [Tooltip("Draws every shadow in bright pink so you can SEE whether they are being made and where they land. Untick when done.")]
    [SerializeField] private bool debugBrightShadows = false;

    [Header("Performance")]
    [Tooltip("How often the scene is searched for new things to shadow (foes that spawn, pickups...).")]
    [SerializeField, Min(0.1f)] private float scanSeconds = 0.5f;
    [Tooltip("The most sprites that get a shadow at once.")]
    [SerializeField, Min(1)] private int maxSprites = 400;

    /// <summary>The way shadows fall, in degrees.</summary>
    public float Angle { get { return angle; } }

    /// <summary>A unit vector pointing the way shadows fall.</summary>
    public Vector2 Direction
    {
        get
        {
            float a = angle * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }
    }

    public void SetAngle(float degrees) { angle = Mathf.DeltaAngle(0f, degrees); }

    // ------------------------------------------------------------ data

    private class SpriteEntry
    {
        public SpriteRenderer source;
        public SpriteRenderer layerSource;   // where the sorting comes from (the body, for a jump copy)
        public SpriteRenderer shadow;
        public Transform shadowT;   // the pivot: places and stretches the shadow
        public Transform childT;    // holds the shadow's SpriteRenderer
        public TopDownJump jump;
        public SortingGroup group;   // the outermost SortingGroup the thing is inside (it decides the real draw order), or null
        public bool isJumpCopy;
        public float height;
    }

    private class TileEntry
    {
        public Tilemap source;
        public TilemapRenderer sourceRenderer;
        public Tilemap clone;
        public TilemapRenderer cloneRenderer;
        public float height;
        public bool fillDirty = true;
        public bool lightDirty = true;
        public float nextFill;
        public float nextLight;
        public int lightVersion = -1;
        public Vector3 lastOffset = new Vector3(float.NaN, 0f, 0f);
    }

    private readonly List<SpriteEntry> spriteEntries = new List<SpriteEntry>();
    private readonly List<TileEntry> tileEntries = new List<TileEntry>();
    private readonly Dictionary<Tilemap, TileEntry> tileBySource = new Dictionary<Tilemap, TileEntry>();
    private readonly HashSet<SpriteRenderer> spriteSources = new HashSet<SpriteRenderer>();
    private readonly Dictionary<int, float> tileHeights = new Dictionary<int, float>();
    private readonly Dictionary<int, float> spriteHeights = new Dictionary<int, float>();
    private readonly List<TilemapRenderer> groundRenderers = new List<TilemapRenderer>();
    private readonly Dictionary<int, int> topTileOrder = new Dictionary<int, int>();
    private readonly List<string> notes = new List<string>();
    private const float ZBias = 0.01f;   // pushes a shadow a hair behind the thing it belongs to when both share an Order In Layer
    private readonly Dictionary<Sprite, Tile> tileCache = new Dictionary<Sprite, Tile>();
    private readonly List<UnityEngine.Object> madeAssets = new List<UnityEngine.Object>();
    private float nextScan;
    private bool loggedStart;
    private readonly Dictionary<TopDownJump, SpriteEntry> playerCaster = new Dictionary<TopDownJump, SpriteEntry>();

    // ------------------------------------------------------------ lifecycle

    private void OnEnable()
    {
        if (Current != null && Current != this)
        {
            Debug.LogWarning("FakeDepthShadows on '" + name + "' was switched off because '" + Current.name +
                             "' is already running. Keep only one, or every sprite gets two shadows.", this);
            enabled = false;
            return;
        }
        Current = this;
        Tilemap.tilemapTileChanged += OnTileChanged;
        nextScan = 0f;
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= OnTileChanged;
        if (Current == this) Current = null;
        ClearAll();
    }

    private void Update()
    {
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + scanSeconds;
            Scan();
        }
    }

    private void LateUpdate()
    {
        SyncTiles();
        SyncSprites();
    }

    /// <summary>Prints what has a shadow, on which Sorting Layer and Order In Layer, and what was left out and why.</summary>
    [ContextMenu("Log what has a shadow")]
    public void LogStatus()
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.AppendLine("FakeDepthShadows: " + tileEntries.Count + " tilemaps and " + spriteEntries.Count + " sprites have a shadow. Angle " + angle + ", Length " + length + ".");

        for (int i = 0; i < tileEntries.Count; i++)
        {
            TileEntry e = tileEntries[i];
            if (e.source == null || e.cloneRenderer == null) continue;
            sb.AppendLine("  Tilemap '" + e.source.name + "'  layer " + SortingLayer.IDToName(e.sourceRenderer.sortingLayerID) +
                          " order " + e.sourceRenderer.sortingOrder + "  height " + e.height +
                          "  -> shadow order " + e.cloneRenderer.sortingOrder + (e.clone.GetUsedTilesCount() == 0 ? "  (NO TILES COPIED)" : ""));
        }

        Dictionary<string, int> perLayer = new Dictionary<string, int>();
        for (int i = 0; i < spriteEntries.Count; i++)
        {
            SpriteEntry e = spriteEntries[i];
            if (e.source == null) continue;
            SpriteRenderer sorter = e.layerSource != null ? e.layerSource : e.source;
            string key = SortingLayer.IDToName(sorter.sortingLayerID);
            int n;
            perLayer.TryGetValue(key, out n);
            perLayer[key] = n + 1;
        }
        foreach (KeyValuePair<string, int> kv in perLayer) sb.AppendLine("  Sprites on " + kv.Key + ": " + kv.Value);

        for (int i = 0; i < notes.Count; i++) sb.AppendLine("  " + notes[i]);
        Debug.Log(sb.ToString(), this);
    }

    /// <summary>Forget every shadow and make them again from scratch.</summary>
    [ContextMenu("Rebuild all shadows")]
    public void Rebuild()
    {
        ClearAll();
        nextScan = 0f;
    }

    private void OnTileChanged(Tilemap map, Tilemap.SyncTile[] tiles)
    {
        TileEntry e;
        if (map != null && tileBySource.TryGetValue(map, out e))
        {
            e.fillDirty = true;
            e.nextFill = Time.unscaledTime + 0.05f;
        }
    }

    // ------------------------------------------------------------ finding things

    private void BuildHeights()
    {
        tileHeights.Clear();
        spriteHeights.Clear();
        if (layerHeights == null) return;

        for (int i = 0; i < layerHeights.Length; i++)
        {
            LayerHeight lh = layerHeights[i];
            if (lh == null || string.IsNullOrEmpty(lh.sortingLayer)) continue;

            int id = SortingLayer.NameToID(lh.sortingLayer);
            if (!SortingLayer.IsValid(id))
            {
                Debug.LogWarning("FakeDepthShadows: there is no sorting layer called \"" + lh.sortingLayer + "\". That entry is ignored.", this);
                continue;
            }
            tileHeights[id] = lh.height;
            spriteHeights[id] = lh.spriteHeight;
        }
    }

    private float TileHeightOf(int sortingLayerId)
    {
        float h;
        return tileHeights.TryGetValue(sortingLayerId, out h) ? h : defaultHeight;
    }

    // A Tilemap's height: its name first (Background / Middleground / Foreground), then its Sorting Layer.
    private float TileHeightFor(Tilemap tm, int sortingLayerId)
    {
        if (tilemapHeights != null)
        {
            for (int i = 0; i < tilemapHeights.Length; i++)
            {
                TilemapHeight th = tilemapHeights[i];
                if (th == null || string.IsNullOrEmpty(th.nameContains)) continue;
                if (tm.name.IndexOf(th.nameContains, StringComparison.OrdinalIgnoreCase) >= 0) return th.height;
            }
        }

        // No name rule fits: the level the world put this Tilemap on is its height (0 = the ground, no shadow).
        TopDownLevelWorld world = TopDownLevelWorld.Active;
        if (world != null && world.HasTilemaps)
        {
            int level = world.LevelOfTilemap(tm);
            if (level >= 0) return level;
        }

        return TileHeightOf(sortingLayerId);
    }

    private float SpriteHeightOf(int sortingLayerId)
    {
        float h;
        return spriteHeights.TryGetValue(sortingLayerId, out h) ? h : defaultSpriteHeight;
    }

    // The highest Order In Layer of any Tilemap on a Sorting Layer (the floor of that level). A shadow must be drawn ABOVE it
    // or the floor would cover the shadow of what stands on it.
    private void RefreshGround(Tilemap[] maps)
    {
        groundRenderers.Clear();
        topTileOrder.Clear();
        for (int i = 0; i < maps.Length; i++)
        {
            Tilemap tm = maps[i];
            if (tm == null || tm.transform.IsChildOf(transform)) continue;
            if (tm.name.StartsWith("Fake Shadow Tilemap", StringComparison.Ordinal)) continue;

            TilemapRenderer tr = tm.GetComponent<TilemapRenderer>();
            if (tr == null || ignored.Contains(tr)) continue;

            groundRenderers.Add(tr);
            int id = tr.sortingLayerID;
            int top;
            if (!topTileOrder.TryGetValue(id, out top) || tr.sortingOrder > top) topTileOrder[id] = tr.sortingOrder;
        }
    }

    // The highest Order In Layer of the OTHER Tilemaps on this layer that sit below "order".
    private int TileOrderBelow(int layerId, int order)
    {
        int best = int.MinValue;
        for (int i = 0; i < groundRenderers.Count; i++)
        {
            TilemapRenderer tr = groundRenderers[i];
            if (tr == null || tr.sortingLayerID != layerId) continue;
            if (tr.sortingOrder < order && tr.sortingOrder > best) best = tr.sortingOrder;
        }
        return best;
    }

    private bool IsAllowed(GameObject go)
    {
        if ((ignorePhysicsLayers.value & (1 << go.layer)) != 0) return false;

        string n = go.name;
        for (int i = 0; i < ignoreNames.Length; i++)
        {
            if (string.IsNullOrEmpty(ignoreNames[i])) continue;
            if (n.IndexOf(ignoreNames[i], StringComparison.OrdinalIgnoreCase) >= 0) return false;
        }
        return true;
    }

    private void Scan()
    {
        BuildHeights();
        ignored.RemoveWhere(r => r == null);
        notes.Clear();

        // Inactive objects are included so a level that is switched off right now is ready when it switches on.
        Tilemap[] maps = FindObjectsByType<Tilemap>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        RefreshGround(maps);

        if (includeTilemaps)
        {
            for (int i = 0; i < maps.Length; i++)
            {
                Tilemap tm = maps[i];
                if (tm == null || tileBySource.ContainsKey(tm) || tm.transform.IsChildOf(transform)) continue;
                if (tm.name.StartsWith("Fake Shadow Tilemap", StringComparison.Ordinal)) continue;

                TilemapRenderer tr = tm.GetComponent<TilemapRenderer>();
                if (tr == null || ignored.Contains(tr)) continue;
                if (!IsAllowed(tm.gameObject))
                {
                    notes.Add("Tilemap '" + tm.name + "': skipped (Ignore Names / Ignore Physics Layers).");
                    continue;
                }

                float h = TileHeightFor(tm, tr.sortingLayerID);
                if (h <= 0f)
                {
                    notes.Add("Tilemap '" + tm.name + "' on " + SortingLayer.IDToName(tr.sortingLayerID) + ": no shadow (Tilemap height 0).");
                    continue;
                }

                AddTile(tm, tr, h);
            }
        }

        if (includeSprites)
        {
            // Inactive objects are included: the player's jump copy (TopDownJump) is switched off until the first jump.
            SpriteRenderer[] sprites = FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sprites.Length; i++)
            {
                if (spriteEntries.Count >= maxSprites) break;

                SpriteRenderer r = sprites[i];
                if (r == null || spriteSources.Contains(r) || ignored.Contains(r)) continue;
                if (r.transform.IsChildOf(transform)) continue;
                if (!IsAllowed(r.gameObject)) continue;

                // The jump copy of a player (TopDownJump) is drawn raised; its shadow belongs on the ground, on the body's layer.
                TopDownJump jump = r.GetComponentInParent<TopDownJump>(true);
                bool jumpCopy = jump != null && r.name == "JumpSprite";
                SpriteRenderer layerSource = r;
                if (jumpCopy)
                {
                    SpriteRenderer body = jump.GetComponent<SpriteRenderer>();
                    if (body != null) layerSource = body;
                }

                SortingGroup group = RootGroup(layerSource.transform);
                float h = SpriteHeightOf(group != null ? group.sortingLayerID : layerSource.sortingLayerID);
                if (h <= 0f)
                {
                    notes.Add("Sprite '" + r.name + "' on " + SortingLayer.IDToName(layerSource.sortingLayerID) + ": no shadow (Sprite height 0).");
                    continue;
                }

                AddSprite(r, layerSource, jump, group, jumpCopy, h);
            }
        }

        if (!loggedStart)
        {
            loggedStart = true;
            Debug.Log("FakeDepthShadows is running: " + tileEntries.Count + " tilemaps and " + spriteEntries.Count +
                      " sprites have a shadow. Right-click this component and choose \"Log what has a shadow\" for the details.", this);
        }
    }

    // The outermost enabled SortingGroup above (or on) this object. A thing inside a SortingGroup is drawn where the GROUP says,
    // not where its own renderer says, so the shadow has to follow the group.
    private static SortingGroup RootGroup(Transform t)
    {
        SortingGroup found = null;
        while (t != null)
        {
            SortingGroup g = t.GetComponent<SortingGroup>();
            if (g != null && g.enabled) found = g;
            t = t.parent;
        }
        return found;
    }

    // ------------------------------------------------------------ sprite shadows

    private void AddSprite(SpriteRenderer source, SpriteRenderer layerSource, TopDownJump jump, SortingGroup group, bool jumpCopy, float height)
    {
        GameObject go = new GameObject("Fake Shadow");
        go.layer = source.gameObject.layer;
        go.transform.SetParent(transform, false);

        // A second object inside the first: a turned child under an unevenly scaled parent is what lets a shadow be slanted.
        GameObject child = new GameObject("Fake Shadow Sprite");
        child.layer = go.layer;
        child.transform.SetParent(go.transform, false);

        SpriteRenderer sr = child.AddComponent<SpriteRenderer>();
        sr.enabled = false;
        Ignore(sr);

        SpriteEntry e = new SpriteEntry
        {
            source = source,
            layerSource = layerSource,
            shadow = sr,
            shadowT = go.transform,
            childT = child.transform,
            jump = jump,
            group = group,
            isJumpCopy = jumpCopy,
            height = height
        };
        spriteEntries.Add(e);
        spriteSources.Add(source);
    }

    private void SyncSprites()
    {
        Vector2 dir = Direction;
        PickPlayerCasters();

        for (int i = spriteEntries.Count - 1; i >= 0; i--)
        {
            SpriteEntry e = spriteEntries[i];
            SpriteRenderer s = e.source;

            if (s == null || e.shadow == null)
            {
                RemoveSpriteAt(i);
                continue;
            }

            bool visible = IsShowing(s);
            SpriteEntry caster;
            if (visible && e.jump != null) visible = playerCaster.TryGetValue(e.jump, out caster) && caster == e;
            if (!visible)
            {
                if (e.shadow.enabled) e.shadow.enabled = false;
                continue;
            }

            float lift = (e.isJumpCopy && e.jump != null) ? e.jump.Height : 0f;
            Transform st = s.transform;

            Vector3 basePos = st.position - new Vector3(0f, lift, 0f);
            SpriteRenderer sr = e.shadow;
            sr.sprite = s.sprite;
            sr.flipX = s.flipX;
            sr.flipY = s.flipY;
            if (s.drawMode != SpriteDrawMode.Simple)
            {
                sr.drawMode = s.drawMode;
                sr.size = s.size;
            }

            if (anchorAtFeet)
            {
                PlaceAtFeet(e, s, basePos, lift, dir);
            }
            else
            {
                float reach = length * (e.height + lift * jumpShadowSpread);
                Vector3 pos = basePos + new Vector3(dir.x * reach, dir.y * reach, ZBias);

                e.shadowT.SetPositionAndRotation(pos, st.rotation);
                e.shadowT.localScale = st.lossyScale;
                e.childT.localRotation = Quaternion.identity;
            }

            SpriteRenderer sorter = e.layerSource != null ? e.layerSource : s;
            int layerId = sorter.sortingLayerID;
            int srcOrder = sorter.sortingOrder;
            if (e.group != null && e.group.enabled)
            {
                layerId = e.group.sortingLayerID;
                srcOrder = e.group.sortingOrder;
            }
            int order = srcOrder + shadowOrderOffset;

            // Never under the floor Tilemaps of its own layer, or the floor would hide the shadow.
            int floor = TileOrderBelow(layerId, srcOrder);
            if (floor != int.MinValue && order <= floor) order = floor + 1;

            sr.sortingLayerID = layerId;
            sr.sortingOrder = order;

            Color c = debugBrightShadows ? new Color(1f, 0f, 1f, 0.8f) : shadowColor;
            c.a *= s.color.a;
            if (respectLightRays && TopDownLightRay.Count > 0)
            {
                c.a *= 1f - TopDownLightRay.LightAt(sr.bounds.center);
            }
            sr.color = c;
            sr.enabled = c.a > 0.004f;
        }
    }

    private static bool IsShowing(SpriteRenderer s)
    {
        return s != null && s.enabled && s.gameObject.activeInHierarchy && s.sprite != null && s.color.a > 0.01f;
    }

    // A player can be made of several sprites. Only ONE of them throws the shadow: the jump copy while it shows,
    // otherwise the body, otherwise the biggest sprite showing. Sprites with "shadow" in their name never do.
    private void PickPlayerCasters()
    {
        playerCaster.Clear();
        for (int i = 0; i < spriteEntries.Count; i++)
        {
            SpriteEntry e = spriteEntries[i];
            if (e.jump == null || !IsShowing(e.source)) continue;
            if (e.source.name.IndexOf("shadow", StringComparison.OrdinalIgnoreCase) >= 0) continue;

            SpriteEntry best;
            if (!playerCaster.TryGetValue(e.jump, out best) || CasterScore(e) > CasterScore(best)) playerCaster[e.jump] = e;
        }
    }

    private static float CasterScore(SpriteEntry e)
    {
        if (e.isJumpCopy) return float.MaxValue;
        if (e.source.gameObject == e.jump.gameObject) return float.MaxValue * 0.5f;
        Vector3 size = e.source.bounds.size;
        return size.x * size.y;
    }

    // Lays the sprite down on the ground: the feet stay where they are and every higher point slides along the angle.
    private void PlaceAtFeet(SpriteEntry e, SpriteRenderer s, Vector3 basePos, float lift, Vector2 dir)
    {
        Transform st = s.transform;
        float feetY = s.bounds.min.y - lift + feetOffset;

        float slant = dir.x * stretch * e.height;     // sideways movement per unit of height
        float rise = dir.y * stretch * e.height;      // up or down movement per unit of height
        if (Mathf.Abs(rise) < minThickness) rise = rise > 0.0001f ? minThickness : -minThickness;

        // The sprite's own rotation and scale...
        float turn = st.eulerAngles.z * Mathf.Deg2Rad;
        Vector3 scale = st.lossyScale;
        float a = Mathf.Cos(turn) * scale.x, b = -Mathf.Sin(turn) * scale.y;
        float c = Mathf.Sin(turn) * scale.x, d = Mathf.Cos(turn) * scale.y;

        // ...followed by the slant.
        float m00 = a + slant * c, m01 = b + slant * d;
        float m10 = rise * c, m11 = rise * d;

        // Split that into turn, scale, turn, which two Transforms can show.
        float ee = (m00 + m11) * 0.5f, f = (m00 - m11) * 0.5f;
        float g = (m10 + m01) * 0.5f, h = (m10 - m01) * 0.5f;
        float q = Mathf.Sqrt(ee * ee + h * h), r = Mathf.Sqrt(f * f + g * g);
        float a1 = Mathf.Atan2(g, f), a2 = Mathf.Atan2(h, ee);

        float above = basePos.y - feetY;
        float jumpSlide = length * lift * jumpShadowSpread;
        Vector3 pos = new Vector3(basePos.x + slant * above + dir.x * jumpSlide,
                                  feetY + rise * above + dir.y * jumpSlide,
                                  basePos.z + ZBias);

        e.shadowT.SetPositionAndRotation(pos, Quaternion.Euler(0f, 0f, (a2 + a1) * 0.5f * Mathf.Rad2Deg));
        e.shadowT.localScale = new Vector3(q + r, q - r, 1f);
        e.childT.localRotation = Quaternion.Euler(0f, 0f, (a2 - a1) * 0.5f * Mathf.Rad2Deg);
    }

    private void RemoveSpriteAt(int index)
    {
        SpriteEntry e = spriteEntries[index];
        if (e.source != null) spriteSources.Remove(e.source);
        if (e.shadowT != null) Destroy(e.shadowT.gameObject);
        spriteEntries.RemoveAt(index);
        spriteSources.RemoveWhere(r => r == null);
    }

    // ------------------------------------------------------------ tile shadows

    private void AddTile(Tilemap source, TilemapRenderer sourceRenderer, float height)
    {
        GameObject go = new GameObject("Fake Shadow Tilemap (" + source.name + ")");
        go.layer = source.gameObject.layer;
        go.transform.SetParent(source.transform.parent, false);   // same Grid, so the cells line up

        Tilemap clone = go.AddComponent<Tilemap>();
        clone.tileAnchor = source.tileAnchor;
        clone.color = tileShadowColor;

        TilemapRenderer cr = go.AddComponent<TilemapRenderer>();
        cr.mode = sourceRenderer.mode;
        Ignore(cr);

        TileEntry e = new TileEntry
        {
            source = source,
            sourceRenderer = sourceRenderer,
            clone = clone,
            cloneRenderer = cr,
            height = height
        };
        tileEntries.Add(e);
        tileBySource[source] = e;
    }

    private void SyncTiles()
    {
        Vector2 dir = Direction;

        for (int i = tileEntries.Count - 1; i >= 0; i--)
        {
            TileEntry e = tileEntries[i];
            if (e.source == null || e.clone == null)
            {
                RemoveTileAt(i);
                continue;
            }

            Transform st = e.source.transform;
            Transform ct = e.clone.transform;

            // Moved along the angle, in the Grid's own space.
            Vector3 worldOffset = new Vector3(dir.x, dir.y, 0f) * (length * e.height);
            Transform parent = ct.parent;
            Vector3 localOffset = parent != null ? parent.InverseTransformVector(worldOffset) : worldOffset;
            ct.localPosition = st.localPosition + localOffset + new Vector3(0f, 0f, ZBias);
            ct.localRotation = st.localRotation;
            ct.localScale = st.localScale;

            e.cloneRenderer.enabled = e.sourceRenderer.enabled && st.gameObject.activeInHierarchy;
            int layerId = e.sourceRenderer.sortingLayerID;
            int order = e.sourceRenderer.sortingOrder + shadowOrderOffset;

            // A wall on the same layer as its floor: put the shadow above the floor, just behind the wall.
            int below = TileOrderBelow(layerId, e.sourceRenderer.sortingOrder);
            if (below != int.MinValue && order <= below) order = below + 1;

            e.cloneRenderer.sortingLayerID = layerId;
            e.cloneRenderer.sortingOrder = order;
            Color tint = debugBrightShadows ? new Color(1f, 0f, 1f, 0.8f) : tileShadowColor;
            if (e.clone.color != tint) e.clone.color = tint;

            if (e.fillDirty && Time.unscaledTime >= e.nextFill)
            {
                FillClone(e);
                e.fillDirty = false;
                e.lightDirty = true;
            }

            if ((worldOffset - e.lastOffset).sqrMagnitude > 0.00001f || float.IsNaN(e.lastOffset.x))
            {
                e.lastOffset = worldOffset;
                e.lightDirty = true;
            }
            if (respectLightRays && e.lightVersion != TopDownLightRay.Version)
            {
                e.lightVersion = TopDownLightRay.Version;
                e.lightDirty = true;
            }

            if (e.lightDirty && Time.unscaledTime >= e.nextLight)
            {
                e.lightDirty = false;
                e.nextLight = Time.unscaledTime + 0.1f;
                ApplyLight(e);
            }
        }
    }

    // Copies the source's tiles onto the shadow Tilemap as plain "FakeShadow" tiles.
    private void FillClone(TileEntry e)
    {
        Tilemap src = e.source;
        Tilemap dst = e.clone;
        dst.ClearAllTiles();

        List<TileChangeData> changes = new List<TileChangeData>();
        foreach (Vector3Int pos in src.cellBounds.allPositionsWithin)
        {
            TileBase t = src.GetTile(pos);
            if (t == null) continue;

            Sprite s = src.GetSprite(pos);
            if (s == null || IsSkippedTile(t, s)) continue;

            changes.Add(new TileChangeData(pos, ShadowTileFor(s), Color.white, src.GetTransformMatrix(pos)));
        }

        if (changes.Count > 0) dst.SetTiles(changes.ToArray(), true);
        else Debug.LogWarning("FakeDepthShadows: Tilemap '" + src.name + "' has no tiles to copy (or all of them are hazard tiles).", src);
    }

    // Tiles under a light ray fade out (a tile at a time).
    private void ApplyLight(TileEntry e)
    {
        Tilemap dst = e.clone;
        bool use = respectLightRays && TopDownLightRay.Count > 0;

        foreach (Vector3Int pos in dst.cellBounds.allPositionsWithin)
        {
            if (!dst.HasTile(pos)) continue;

            float hide = use ? TopDownLightRay.LightAt(dst.GetCellCenterWorld(pos)) : 0f;
            Color c = new Color(1f, 1f, 1f, 1f - hide);
            if (dst.GetColor(pos) != c) dst.SetColor(pos, c);
        }
    }

    private bool IsSkippedTile(TileBase t, Sprite s)
    {
        if (skipTileNames == null) return false;

        string names = t.name + "|" + s.name;
        for (int i = 0; i < skipTileNames.Length; i++)
        {
            if (string.IsNullOrEmpty(skipTileNames[i])) continue;
            if (names.IndexOf(skipTileNames[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    // One plain tile per source sprite, named "FakeShadow".
    private Tile ShadowTileFor(Sprite s)
    {
        Tile t;
        if (tileCache.TryGetValue(s, out t) && t != null) return t;

        // Lava, water and spike tiles never get here (they are skipped), so the original sprite can be used as it is.
        t = ScriptableObject.CreateInstance<Tile>();
        t.name = "FakeShadow";
        t.sprite = s;
        t.color = Color.white;
        t.flags = TileFlags.None;
        t.colliderType = Tile.ColliderType.None;
        madeAssets.Add(t);

        tileCache[s] = t;
        return t;
    }

    private void RemoveTileAt(int index)
    {
        TileEntry e = tileEntries[index];
        if (e.source != null) tileBySource.Remove(e.source);
        if (e.clone != null) Destroy(e.clone.gameObject);
        tileEntries.RemoveAt(index);

        // A source that was destroyed leaves a dead key behind.
        List<Tilemap> dead = null;
        foreach (KeyValuePair<Tilemap, TileEntry> kv in tileBySource)
        {
            if (kv.Key == null)
            {
                if (dead == null) dead = new List<Tilemap>();
                dead.Add(kv.Key);
            }
        }
        if (dead != null)
        {
            for (int i = 0; i < dead.Count; i++) tileBySource.Remove(dead[i]);
        }
    }

    // ------------------------------------------------------------ cleanup

    private void ClearAll()
    {
        for (int i = 0; i < spriteEntries.Count; i++)
        {
            if (spriteEntries[i].shadowT != null) Destroy(spriteEntries[i].shadowT.gameObject);
        }
        spriteEntries.Clear();
        spriteSources.Clear();

        for (int i = 0; i < tileEntries.Count; i++)
        {
            if (tileEntries[i].clone != null) Destroy(tileEntries[i].clone.gameObject);
        }
        tileEntries.Clear();
        tileBySource.Clear();

        for (int i = 0; i < madeAssets.Count; i++)
        {
            if (madeAssets[i] != null) Destroy(madeAssets[i]);
        }
        madeAssets.Clear();
        tileCache.Clear();
    }
}
