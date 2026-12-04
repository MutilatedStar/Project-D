using System;
using System.Collections.Generic;
using UnityEngine;
using Ilumisoft.HealthSystem;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// ======================================================================================================================================
//  POLARITY SHIFT - shared helpers. Plain static classes: nothing to add to a scene.
//
//  Everything Polarity Shift adds lives in Assets/Scripts/Polarity. It EXTENDS the existing stage system (StageDefinition /
//  StageLauncher / StageCatalog / LevelResults / DifficultyRules / CoopHealth / HealthDrain); it does not replace any of it.
// ======================================================================================================================================

/// <summary>The two magnetic modes. Attract pulls metal toward the robot, Repel pushes it away.</summary>
public enum PolarityMode { Attract = 0, Repel = 1 }

/// <summary>The one colour palette (dark research facility, glowing polarity colours).</summary>
public static class PolarityColors
{
    public static readonly Color Attract   = new Color(0.25f, 0.85f, 1.00f, 1f);
    public static readonly Color Repel     = new Color(1.00f, 0.45f, 0.25f, 1f);
    public static readonly Color Backdrop  = new Color(0.025f, 0.03f, 0.045f, 1f);
    public static readonly Color FloorA    = new Color(0.075f, 0.095f, 0.125f, 1f);
    public static readonly Color FloorB    = new Color(0.088f, 0.110f, 0.145f, 1f);
    public static readonly Color Wall      = new Color(0.165f, 0.205f, 0.275f, 1f);
    public static readonly Color WallEdge  = new Color(0.300f, 0.360f, 0.460f, 1f);
    public static readonly Color Crate     = new Color(0.55f, 0.60f, 0.68f, 1f);
    public static readonly Color CrateDark = new Color(0.30f, 0.34f, 0.42f, 1f);
    public static readonly Color Hazard    = new Color(1.00f, 0.88f, 0.25f, 1f);
    public static readonly Color Timed     = new Color(0.95f, 0.35f, 0.85f, 1f);
    public static readonly Color Good      = new Color(0.35f, 0.85f, 0.55f, 1f);
    public static readonly Color Bad       = new Color(1.00f, 0.36f, 0.36f, 1f);
    public static readonly Color Core      = new Color(0.55f, 1.00f, 0.45f, 1f);

    public static Color For(PolarityMode mode) { return mode == PolarityMode.Attract ? Attract : Repel; }
}

/// <summary>Rigidbody2D properties that were renamed in Unity 6 (drag -> linearDamping, velocity -> linearVelocity). One place, both versions.</summary>
public static class PolarityPhysics
{
    public static Vector2 GetVelocity(Rigidbody2D rb)
    {
#if UNITY_6000_0_OR_NEWER
        return rb.linearVelocity;
#else
        return rb.velocity;
#endif
    }

    public static void SetVelocity(Rigidbody2D rb, Vector2 v)
    {
#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity = v;
#else
        rb.velocity = v;
#endif
    }

    public static void SetDamping(Rigidbody2D rb, float damping)
    {
#if UNITY_6000_0_OR_NEWER
        rb.linearDamping = damping;
#else
        rb.drag = damping;
#endif
    }

    /// <summary>Lets a BoxCollider2D / PolygonCollider2D feed a CompositeCollider2D (renamed in Unity 6).</summary>
    public static void UseInComposite(Collider2D c)
    {
#if UNITY_6000_0_OR_NEWER
        c.compositeOperation = Collider2D.CompositeOperation.Merge;
#else
        c.usedByComposite = true;
#endif
    }
}

/// <summary>FindObjectOfType / FindFirstObjectByType, whichever this Unity version has.</summary>
public static class PolarityFind
{
    public static T First<T>() where T : UnityEngine.Object
    {
#if UNITY_2023_1_OR_NEWER
        return UnityEngine.Object.FindFirstObjectByType<T>();
#else
        return UnityEngine.Object.FindObjectOfType<T>();
#endif
    }
}

/// <summary>
/// Polarity Shift's own three keys, read straight from the keyboard / mouse (works with the old Input Manager, the new Input System, or both).
/// They were picked to not collide with the existing player keys (move WASD, F attack, E interact, Q / R weapon, Tab inventory, Shift sprint, P / Esc pause).
///     Fire the pulse        Z   or  left mouse button
///     Switch polarity       X   or  right mouse button
///     Restart the room      Backspace
/// </summary>
public static class PolarityInput
{
    public static bool PulsePressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Z) || Input.GetMouseButtonDown(0)) return true;
#endif
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null && k.zKey.wasPressedThisFrame) return true;
        Mouse m = Mouse.current;
        if (m != null && m.leftButton.wasPressedThisFrame) return true;
#endif
        return false;
    }

    public static bool SwitchPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.X) || Input.GetMouseButtonDown(1)) return true;
#endif
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null && k.xKey.wasPressedThisFrame) return true;
        Mouse m = Mouse.current;
        if (m != null && m.rightButton.wasPressedThisFrame) return true;
#endif
        return false;
    }

    public static bool RestartPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Backspace)) return true;
#endif
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null && k.backspaceKey.wasPressedThisFrame) return true;
#endif
        return false;
    }

    /// <summary>True while a pause menu, the Lights Out screen or the results panel owns the keyboard.</summary>
    public static bool Blocked
    {
        get { return Time.timeScale <= 0.0001f || LightsOutScreen.BlocksInput || LevelResults.BlocksInput; }
    }
}

/// <summary>Finding the robot. The brief is single player: Player 1 is the robot (the co-op machinery is still there but unused).</summary>
public static class PolarityPlayer
{
    public static CoopHealth Current
    {
        get
        {
            CoopHealth first = null;
            for (int i = 0; i < CoopHealth.Players.Count; i++)
            {
                CoopHealth p = CoopHealth.Players[i];
                if (p == null) continue;
                if (p.PlayerNumber == 1) return p;
                if (first == null) first = p;
            }
            return first;
        }
    }

    /// <summary>The middle of the robot's collider (its feet box). This is the point every hazard, pickup and the pulse itself use.</summary>
    public static Vector2 Center(CoopHealth player)
    {
        if (player == null) return Vector2.zero;
        Collider2D c = player.GetComponent<Collider2D>();
        if (c == null) c = player.GetComponentInChildren<Collider2D>();
        if (c == null) c = player.GetComponentInParent<Collider2D>();
        return c != null ? (Vector2)c.bounds.center : (Vector2)player.transform.position;
    }
}

/// <summary>
/// Hazard damage in one place: scaled by DifficultyRules (Easy 0.5x, Normal 1x, Hard 2x, Hard danger mode 4x) and followed by a short
/// invulnerability window, so one electric tile or one arrow can never hit twice in a row.
/// Damage is given as a FRACTION of the robot's max health, so it works whatever max health the prefab uses.
/// It goes through CoopHealth.ApplyDamage, so the existing Invincible / Grace rules still apply.
/// </summary>
public static class PolarityDamage
{
    public const float InvulnerableSeconds = 1.0f;

    private static readonly Dictionary<int, float> nextHit = new Dictionary<int, float>();

    public static bool IsInvulnerable(CoopHealth player)
    {
        if (player == null) return true;
        float until;
        return nextHit.TryGetValue(player.GetInstanceID(), out until) && Time.time < until;
    }

    /// <summary>Returns true if the hit landed.</summary>
    public static bool Hurt(CoopHealth player, float fractionOfMaxHealth)
    {
        if (player == null || !player.IsAlive || IsInvulnerable(player)) return false;

        nextHit[player.GetInstanceID()] = Time.time + InvulnerableSeconds;
        float amount = Mathf.Max(player.MaxHealth, 1f) * fractionOfMaxHealth * DifficultyRules.TrapDamageScale;
        player.ApplyDamage(amount);
        return true;
    }

    public static void Clear() { nextHit.Clear(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { nextHit.Clear(); }
}

/// <summary>Turns the robot red while Hard-mode danger mode is on, and puts its colours back afterwards.</summary>
public static class PolarityDangerTint
{
    private static readonly Dictionary<SpriteRenderer, Color> original = new Dictionary<SpriteRenderer, Color>();
    private static readonly Color Red = new Color(1f, 0.25f, 0.25f, 1f);

    public static void Apply(CoopHealth player, bool on)
    {
        if (on)
        {
            if (player == null) return;
            SpriteRenderer[] renderers = player.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer r = renderers[i];
                if (r == null || r.name == "Shadow") continue;
                if (!original.ContainsKey(r)) original[r] = r.color;
                r.color = Color.Lerp(original[r], Red, 0.7f);
            }
        }
        else
        {
            foreach (KeyValuePair<SpriteRenderer, Color> kv in original)
            {
                if (kv.Key != null) kv.Key.color = kv.Value;
            }
            original.Clear();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { original.Clear(); }
}

/// <summary>
/// Run-wide state: what the robot has collected this room and this run. Static on purpose, so it survives the scene reload between rooms.
/// (Per-room SCORE and RANK still belong to CoopScore / LevelResults / LevelRecords; this only adds the run totals and the core counter.)
/// </summary>
public static class PolarityRun
{
    public const int RoomCount = 5;

    public static int RoomCores { get; private set; }
    public static int RunCores { get; private set; }
    public static int RunScore { get; private set; }
    public static int RoomsCleared { get; private set; }

    /// <summary>Set right before a room-to-room scene reload so the next room keeps the run totals. Anything else starts a fresh run.</summary>
    public static bool ContinuingRun;

    public static float RoomStartTime { get; private set; }
    public static float RoomSeconds { get { return Mathf.Max(0f, Time.time - RoomStartTime); } }

    public static event Action Changed;

    public static void ResetRun()
    {
        RoomCores = 0; RunCores = 0; RunScore = 0; RoomsCleared = 0;
        DifficultyRules.SetDanger(false);
        Raise();
    }

    public static void BeginRoom()
    {
        RoomCores = 0;
        RoomStartTime = Time.time;
        DifficultyRules.SetDanger(false);
        PolarityDamage.Clear();
        Raise();
    }

    public static void AddCore()
    {
        RoomCores++; RunCores++;
        Raise();
    }

    /// <summary>The room is being restarted: what this attempt collected no longer counts.</summary>
    public static void AbandonAttempt()
    {
        RunCores = Mathf.Max(0, RunCores - RoomCores);
        RoomCores = 0;
        Raise();
    }

    public static void CompleteRoom(int roomScore)
    {
        RoomsCleared++;
        RunScore += Mathf.Max(0, roomScore);
        Raise();
    }

    private static void Raise() { if (Changed != null) Changed(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        RoomCores = 0; RunCores = 0; RunScore = 0; RoomsCleared = 0; ContinuingRun = false; RoomStartTime = 0f;
        Changed = null;
    }
}

/// <summary>Sprites made in code (so the rooms need no art files) and the draw order every room object uses.</summary>
public static class PolarityArt
{
    public const int OrderBackdrop = -100;
    public const int OrderFloor = -50;
    public const int OrderMark = -45;
    public const int OrderHazard = -40;
    public const int OrderPlate = -35;
    public const int OrderPad = -34;
    public const int OrderWall = -20;
    public const int OrderDoor = -10;
    public const int OrderItem = 5;
    public const int OrderCrate = 6;
    public const int OrderArrow = 8;
    public const int OrderFx = 20;
    /// <summary>On the wall layer, above the painted wall Tilemap (arrow trap bodies and muzzles).</summary>
    public const int OrderWallTop = 10;

    // Sorting layers the dungeon already uses. The robot is on the "item" layer at order 2; floor-level objects (negative orders) sit below it,
    // crates / cores / arrows (orders 5 and up) above it. The walls are on a higher layer, so they draw over the robot like the dungeon's walls do.
    private const int DefaultItemLayerId = -1869315837;
    private const int DefaultWallLayerId = 714069359;

    private static PolarityTileSet tiles;
    private static bool tilesLoaded;

    /// <summary>The Tile Palette sprites (Assets/Resources/PolarityTileSet). Null if the asset is missing; everything then draws as plain coloured shapes.</summary>
    public static PolarityTileSet Tiles
    {
        get
        {
            if (!tilesLoaded) { tiles = Resources.Load<PolarityTileSet>(PolarityTileSet.ResourceName); tilesLoaded = true; }
            return tiles;
        }
    }

    /// <summary>The sprite material the painted Tilemaps use (set by PolarityRoom), so room objects are lit exactly like the floor and walls.</summary>
    public static Material SharedMaterial;

    /// <summary>
    /// The material every room sprite is drawn with: the one named on PolarityTileSet (Material/MT Tileset, which renders correctly in this project),
    /// otherwise the sprite material a painted tilemap already had.
    /// </summary>
    public static Material SpriteMaterial
    {
        get
        {
            Material forced = Tiles != null ? Tiles.spriteMaterial : null;
            return forced != null ? forced : SharedMaterial;
        }
    }

    public static int ItemLayerId { get { return Tiles != null ? Tiles.itemLayerId : DefaultItemLayerId; } }
    public static int WallLayerId { get { return Tiles != null ? Tiles.wallLayerId : DefaultWallLayerId; } }

    private static bool IsWallOrder(int order)
    {
        return order == OrderWall || order == OrderWall + 1 || order == OrderWallTop || order == OrderWallTop + 1;
    }

    /// <summary>Sorting layer, order and material for any sprite a room draws.</summary>
    public static void Style(SpriteRenderer sr, int order)
    {
        if (sr == null) return;
        sr.sortingLayerID = IsWallOrder(order) ? WallLayerId : ItemLayerId;
        sr.sortingOrder = order;
        Material material = SpriteMaterial;
        if (material != null) sr.sharedMaterial = material;
    }

    /// <summary>The palette sprite if there is one, otherwise the plain fallback shape.</summary>
    public static Sprite Pick(Sprite palette, Sprite fallback) { return palette != null ? palette : fallback; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { tilesLoaded = false; tiles = null; SharedMaterial = null; }

    private static Sprite square, circle, ring;
    private static readonly Sprite[] triangles = new Sprite[4];

    public static Sprite Square
    {
        get
        {
            if (square == null)
            {
                Texture2D t = NewTexture(4);
                for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) t.SetPixel(x, y, Color.white);
                t.Apply();
                square = Sprite.Create(t, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
                square.hideFlags = HideFlags.HideAndDontSave;
            }
            return square;
        }
    }

    public static Sprite Circle
    {
        get
        {
            if (circle == null) circle = MakeRound(64, 0f);
            return circle;
        }
    }

    /// <summary>A thin ring, 1 world unit across at scale 1. Scale it to 2 x radius.</summary>
    public static Sprite Ring
    {
        get
        {
            if (ring == null) ring = MakeRound(128, 4f);
            return ring;
        }
    }

    /// <summary>A right-angle triangle filling one corner of a 1x1 cell. corner: 0 = TL, 1 = TR, 2 = BL, 3 = BR.</summary>
    public static Sprite Triangle(int corner)
    {
        corner = Mathf.Clamp(corner, 0, 3);
        if (triangles[corner] == null)
        {
            const int n = 16;
            Texture2D t = NewTexture(n);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int u, v;
                    switch (corner)
                    {
                        case 0: u = x; v = n - 1 - y; break;
                        case 1: u = n - 1 - x; v = n - 1 - y; break;
                        case 2: u = x; v = y; break;
                        default: u = n - 1 - x; v = y; break;
                    }
                    t.SetPixel(x, y, u + v <= n - 1 ? Color.white : Color.clear);
                }
            }
            t.Apply();
            triangles[corner] = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            triangles[corner].hideFlags = HideFlags.HideAndDontSave;
        }
        return triangles[corner];
    }

    /// <summary>The three corners of the bevel triangle, in local space, for its collider.</summary>
    public static Vector2[] TrianglePoints(int corner)
    {
        Vector2 tl = new Vector2(-0.5f, 0.5f), tr = new Vector2(0.5f, 0.5f), bl = new Vector2(-0.5f, -0.5f), br = new Vector2(0.5f, -0.5f);
        switch (corner)
        {
            case 0: return new[] { tl, tr, bl };
            case 1: return new[] { tr, tl, br };
            case 2: return new[] { bl, tl, br };
            default: return new[] { br, tr, bl };
        }
    }

    /// <summary>Makes a sprite object whatever the sprite's own size is: it is scaled so it covers `size` world units, centred on pos (world space).</summary>
    public static SpriteRenderer Make(Transform parent, string name, Sprite sprite, Color color, int order, Vector2 worldPos, Vector2 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);

        Vector2 native = sprite != null ? (Vector2)sprite.bounds.size : Vector2.one;
        if (native.x <= 0.0001f) native.x = 1f;
        if (native.y <= 0.0001f) native.y = 1f;
        go.transform.localScale = new Vector3(size.x / native.x, size.y / native.y, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        Style(sr, order);
        return sr;
    }

    private static Texture2D NewTexture(int size)
    {
        Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.filterMode = FilterMode.Point;
        t.wrapMode = TextureWrapMode.Clamp;
        t.hideFlags = HideFlags.HideAndDontSave;
        return t;
    }

    // thickness 0 = filled disc, otherwise a ring this many pixels wide
    private static Sprite MakeRound(int size, float thickness)
    {
        Texture2D t = NewTexture(size);
        t.filterMode = FilterMode.Bilinear;
        float c = (size - 1) * 0.5f, r = size * 0.5f - 1f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float a = d <= r ? 1f : 0f;
                if (thickness > 0f && d < r - thickness) a = 0f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        t.Apply();
        Sprite s = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        s.hideFlags = HideFlags.HideAndDontSave;
        return s;
    }
}
