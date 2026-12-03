using UnityEngine;
using Ilumisoft.HealthSystem;

/// <summary>
/// One tile of electric floor. Hurts the robot while its centre is on the tile (damage goes through PolarityDamage: scaled by DifficultyRules and followed
/// by a short invulnerability window). Crates are metal, not flesh: they cross it freely, which is the whole point of Cable Run.
///
///   Always on (map letter E)     the live lane.
///   Timed (map letter e)         cycles OFF then ON (starts OFF so a fresh attempt never begins with a zap). Flashes pink-white just before it comes on,
///                                so a short strip can be crossed without being hurt if the robot waits for the gap.
/// All timed tiles share one clock (the time since the room attempt began), so a whole strip switches together.
/// </summary>
public class ElectricFloor : MonoBehaviour
{
    [Tooltip("Damage as a fraction of max health, before the difficulty multiplier.")]
    [SerializeField, Range(0f, 1f)] private float damageFraction = 0.08f;
    [SerializeField, Min(0.2f)] private float offSeconds = 2.0f;
    [SerializeField, Min(0.2f)] private float onSeconds = 1.6f;
    [SerializeField, Min(0.1f)] private float warnSeconds = 0.5f;

    private bool timed;
    private bool palette;
    private SpriteRenderer baseTile, spark;
    private float seed;

    public bool IsLive
    {
        get
        {
            if (!timed) return true;
            return Phase() >= offSeconds;
        }
    }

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
        Vector2 p = transform.position;
        seed = Random.value * 50f;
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
        if (!IsLive) return;
        Vector2 c = transform.position;
        for (int i = 0; i < CoopHealth.Players.Count; i++)
        {
            CoopHealth p = CoopHealth.Players[i];
            if (p == null || !p.IsAlive) continue;
            Vector2 d = PolarityPlayer.Center(p) - c;
            if (Mathf.Abs(d.x) <= 0.5f && Mathf.Abs(d.y) <= 0.5f) PolarityDamage.Hurt(p, damageFraction);
        }
    }
}
