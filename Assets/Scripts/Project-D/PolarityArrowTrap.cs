using UnityEngine;

/// <summary>
/// POLARITY SHIFT'S arrow trap (the general trap system has its own, ArrowTrap, which TrapPlacer uses). A fixed arrow trap set into a wall. It never moves and never aims: every Interval seconds it fires one arrow straight along its Direction, after a short
/// flashing warning at the muzzle. That is the whole behaviour (no chasing, no AI), so it is a hazard the player can read and time.
/// Arrows are stopped by walls, doors and crates (a crate is a shield), and hurt the robot (PolarityDamage).
/// Arrows are parented to the room's contents, so restarting or leaving the room removes every arrow in flight.
/// </summary>
public class PolarityArrowTrap : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float interval = 2.4f;
    [SerializeField, Min(0f)] private float firstDelay = 1.6f;
    [SerializeField, Min(0.1f)] private float warnSeconds = 0.5f;
    [SerializeField, Min(1f)] private float arrowSpeed = 6f;
    [Tooltip("Damage as a fraction of max health, before the difficulty multiplier.")]
    [SerializeField, Range(0f, 1f)] private float damageFraction = 0.12f;

    private Vector2 direction = Vector2.down;
    private float timer;
    private SpriteRenderer muzzle;

    public Vector2 Direction { get { return direction; } }

    public void Setup(Vector2 fireDirection)
    {
        direction = fireDirection.normalized;
        timer = firstDelay;
        Vector2 p = transform.position;
        PolarityTileSet t = PolarityArt.Tiles;
        if (t != null && t.trap != null) PolarityArt.Make(transform, "Trap Body", t.trap, Color.white, PolarityArt.OrderWallTop, p, new Vector2(0.95f, 0.95f));
        muzzle = PolarityArt.Make(transform, "Muzzle", PolarityArt.Square, PolarityColors.Hazard, PolarityArt.OrderWallTop + 1, p + direction * 0.36f, new Vector2(0.26f, 0.26f));
    }

    private void Update()
    {
        PolarityRoom room = PolarityRoom.Current;
        if (room != null && room.Completing) return;

        timer -= Time.deltaTime;

        if (muzzle != null)
        {
            bool warning = timer <= warnSeconds;
            Color c = warning ? (Mathf.Repeat(Time.time * 10f, 1f) < 0.5f ? Color.white : PolarityColors.Bad) : new Color(PolarityColors.Hazard.r, PolarityColors.Hazard.g, PolarityColors.Hazard.b, 0.55f);
            muzzle.color = c;
        }

        if (timer > 0f) return;
        timer += interval;
        Fire();
    }

    private void Fire()
    {
        Vector2 start = (Vector2)transform.position + direction * 0.62f;
        GameObject go = new GameObject("Arrow");
        go.transform.SetParent(transform.parent, false);
        go.transform.position = new Vector3(start.x, start.y, 0f);
        ArrowProjectile arrow = go.AddComponent<ArrowProjectile>();
        arrow.Launch(this, direction, arrowSpeed, damageFraction);
    }
}
