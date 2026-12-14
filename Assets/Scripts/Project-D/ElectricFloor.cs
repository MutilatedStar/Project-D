using UnityEngine;
using UnityEngine.Tilemaps;
using Ilumisoft.HealthSystem;

/// <summary>
/// Electric floor, in both of its forms:
///   This component   one tile built by code (map letters E / e). Draws its own base and sparks, and can be timed.
///   Painted tiles    "Electric Floor" tiles on any Tilemap (Traps, for example). ElectricTileDamage, below, finds them by itself. Always on.
/// Both hurt through Zap(), so they never stack. The start-up (the warning flash, or the lightning sign on a switching lane) hurts only a little.
/// Jumping players are not hit. Crates are metal and cross freely.
///
/// Timed tiles (map letter e) cycle OFF then ON, flash just before they come on, and share one clock (the time since the room attempt began).
/// </summary>
public class ElectricFloor : MonoBehaviour
{
    public const float DefaultDamage = 0.08f;   // fraction of max health, before the difficulty multiplier
    public const float StartUpDamage = 0.02f;   // the weak hit during the start-up
    private const float HitCooldown = 0.6f;     // seconds of safety after a zap

    [Tooltip("Damage as a fraction of max health, before the difficulty multiplier.")]
    [SerializeField, Range(0f, 1f)] private float damageFraction = DefaultDamage;
    [SerializeField, Min(0.2f)] private float offSeconds = 2.0f;
    [SerializeField, Min(0.2f)] private float onSeconds = 1.6f;
    [SerializeField, Min(0.1f)] private float warnSeconds = 0.5f;

    private bool timed;
    private bool palette;
    private SpriteRenderer baseTile, spark;
    private float seed;

    // When each player (by number) can next be zapped.
    private static readonly float[] nextHit = new float[TrapPlayers.MaxPlayers + 1];
    private static readonly float[] nextStartUpHit = new float[TrapPlayers.MaxPlayers + 1];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        System.Array.Clear(nextHit, 0, nextHit.Length);
        System.Array.Clear(nextStartUpHit, 0, nextStartUpHit.Length);
    }

    /// <summary>One zap. The weak start-up zap has its own safety window, so it never protects the player from the full one.</summary>
    public static void Zap(CoopHealth p, float fraction, bool startUp)
    {
        int n = p.PlayerNumber;
        if (n < 0 || n >= nextHit.Length) return;
        if (Time.time < (startUp ? nextStartUpHit[n] : nextHit[n])) return;

        float before = p.CurrentHealth;
        TrapDamage.Hurt(p, fraction * p.MaxHealth, "electric floor", false);
        if (p.CurrentHealth >= before) return;   // ignored (grace or invincible): try again next step

        nextStartUpHit[n] = Time.time + HitCooldown;
        if (!startUp) nextHit[n] = Time.time + HitCooldown;
    }

    /// <summary>The point that decides which tile a player is standing on (the same one FloorManager uses).</summary>
    public static Vector2 FeetOf(CoopHealth p)
    {
        FloorManager floor = TrapFloor.Manager;
        return floor != null ? (Vector2)floor.HazardPointOf(p) : (Vector2)TrapPlayers.BoundsOf(p).center;
    }

    public bool IsLive
    {
        get
        {
            if (!timed) return true;
            return Phase() >= offSeconds;
        }
    }

    // The warning flash just before a timed tile comes on.
    private bool IsStartingUp { get { return timed && !IsLive && offSeconds - Phase() <= warnSeconds; } }

    public void Setup(bool timedStrip)
    {
        timed = timedStrip;
        PolarityTileSet t = PolarityArt.Tiles;
        if (palette && baseTile != null && t != null) baseTile.sprite = timed ? PolarityArt.Pick(t.energyGrid, t.hazardStripes) : t.hazardStripes;
    }

    private float Phase()
    {
        float total = offSeconds + onSeconds;
        return Mathf.Repeat(PolarityRun.RoomSeconds, total);
    }

    private void Awake()
    {
        seed = Random.value * 50f;
        if (GetComponentInChildren<Renderer>() == null) BuildArt();   // an object with art of its own keeps its look
    }

    private void BuildArt()
    {
        Vector2 p = transform.position;
        PolarityTileSet t = PolarityArt.Tiles;
        if (t != null && t.hazardStripes != null)
        {
            palette = true;
            // always-on = yellow / black hazard stripes, timed = blue energy grid; the zig-zag flickers over either
            baseTile = PolarityArt.Make(transform, "Electric Base", timed ? PolarityArt.Pick(t.energyGrid, t.hazardStripes) : t.hazardStripes, Color.white, PolarityArt.OrderHazard, p, new Vector2(1f, 1f));
            spark = PolarityArt.Make(transform, "Electric Spark", PolarityArt.Pick(t.spark, PolarityArt.Square), PolarityColors.Hazard, PolarityArt.OrderHazard + 1, p, new Vector2(0.9f, 0.9f));
        }
        else
        {
            baseTile = PolarityArt.Make(transform, "Electric Base", PolarityArt.Square, new Color(0.10f, 0.13f, 0.20f, 1f), PolarityArt.OrderHazard, p, new Vector2(0.96f, 0.96f));
            spark = PolarityArt.Make(transform, "Electric Spark", PolarityArt.Square, PolarityColors.Hazard, PolarityArt.OrderHazard + 1, p, new Vector2(0.8f, 0.8f));
        }
    }

    private void Update()
    {
        if (baseTile == null || spark == null) return;

        bool live = IsLive;
        float flicker = Mathf.PerlinNoise(seed, Time.time * 14f);
        Color on = timed ? PolarityColors.Timed : PolarityColors.Hazard;

        if (live)
        {
            Color c = Color.Lerp(on, Color.white, flicker * 0.5f);
            c.a = 0.35f + 0.55f * flicker;
            spark.color = c;
            baseTile.color = palette ? Color.white : (timed ? new Color(0.25f, 0.10f, 0.25f, 1f) : new Color(0.18f, 0.16f, 0.06f, 1f));
        }
        else
        {
            float toOn = offSeconds - Phase();
            bool warning = toOn <= warnSeconds;
            Color c = warning && Mathf.Repeat(Time.time * 8f, 1f) < 0.5f ? Color.white : on;
            c.a = warning ? 0.75f : 0.12f;
            spark.color = c;
            baseTile.color = palette ? new Color(0.55f, 0.55f, 0.62f, 1f) : new Color(0.10f, 0.13f, 0.20f, 1f);
        }
    }

    private void FixedUpdate()
    {
        bool startUp = IsStartingUp;
        if ((!IsLive && !startUp) || TrapBase.Paused) return;

        Vector2 centre = transform.position;
        for (int n = 1; n <= TrapPlayers.MaxPlayers; n++)
        {
            CoopHealth p = CoopHealth.Get(n);
            if (!TrapPlayers.CanBeHurt(p)) continue;

            Vector2 d = FeetOf(p) - centre;
            if (Mathf.Abs(d.x) <= 0.5f && Mathf.Abs(d.y) <= 0.5f) Zap(p, startUp ? StartUpDamage : damageFraction, startUp);
        }
    }
}

/// <summary>Hurts players standing on painted electric tiles. Starts by itself in Play mode: nothing to attach.</summary>
public class ElectricTileDamage : MonoBehaviour
{
    // A painted cell is electric when its tile name or sprite name contains one of these.
    private static readonly string[] ElectricNames = { "Electric Floor", "electric-floor" };

    // The tile PsCellToggler shows just before a switching lane comes back on. Standing on it only chips.
    private const string WarningTileName = "Decor_Lightning_Sign";

    private Tilemap[] maps = new Tilemap[0];
    private float nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        GameObject go = new GameObject("Electric Tile Damage");
        DontDestroyOnLoad(go);
        go.AddComponent<ElectricTileDamage>();
    }

    private void FixedUpdate()
    {
        if (TrapBase.Paused) return;

        // Stages switch their Tilemaps on and off, so look again now and then.
        if (Time.time >= nextScan)
        {
            nextScan = Time.time + 0.5f;
            maps = FindObjectsByType<Tilemap>(FindObjectsSortMode.None);
        }

        for (int n = 1; n <= TrapPlayers.MaxPlayers; n++)
        {
            CoopHealth p = CoopHealth.Get(n);
            if (!TrapPlayers.CanBeHurt(p)) continue;

            bool startUp;
            if (!OnElectricTile(ElectricFloor.FeetOf(p), out startUp)) continue;

            ElectricFloor.Zap(p, startUp ? ElectricFloor.StartUpDamage : ElectricFloor.DefaultDamage, startUp);
        }
    }

    private bool OnElectricTile(Vector2 point, out bool startingUp)
    {
        startingUp = false;
        for (int i = 0; i < maps.Length; i++)
        {
            Tilemap map = maps[i];
            if (map == null || !map.isActiveAndEnabled) continue;

            Vector3Int cell = map.WorldToCell(point);
            cell.z = 0;
            TileBase tile = map.GetTile(cell);
            if (tile == null) continue;

            if (tile.name == WarningTileName)
            {
                startingUp = true;
                return true;
            }

            Sprite sprite = map.GetSprite(cell);
            if (IsElectric(tile.name) || (sprite != null && IsElectric(sprite.name))) return true;
        }
        return false;
    }

    private static bool IsElectric(string candidate)
    {
        for (int i = 0; i < ElectricNames.Length; i++)
        {
            if (candidate.IndexOf(ElectricNames[i], System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }
}
