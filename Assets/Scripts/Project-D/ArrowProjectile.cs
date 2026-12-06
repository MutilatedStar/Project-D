using UnityEngine;
using Ilumisoft.HealthSystem;

/// <summary>
/// One arrow in flight, created by a PolarityArrowTrap. It moves in a straight line and checks the path it is about to cover each frame with a ray, so it can't skip
/// through a thin collider at speed. The first solid thing it meets ends it: the robot (damage), or a wall / door / crate (nothing). It also times out.
/// </summary>
public class ArrowProjectile : MonoBehaviour
{
    private static readonly RaycastHit2D[] hits = new RaycastHit2D[8];

    private PolarityArrowTrap owner;
    private Vector2 dir;
    private float speed, damageFraction, life = 8f;

    public void Launch(PolarityArrowTrap from, Vector2 direction, float arrowSpeed, float damage)
    {
        owner = from;
        dir = direction;
        speed = arrowSpeed;
        damageFraction = damage;

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, angle);

        SpriteRenderer shaft = PolarityArt.Make(transform, "Shaft", PolarityArt.Square, PolarityColors.Bad, PolarityArt.OrderArrow, transform.position, new Vector2(0.5f, 0.1f));
        shaft.transform.rotation = transform.rotation;
        SpriteRenderer tip = PolarityArt.Make(transform, "Tip", PolarityArt.Square, Color.white, PolarityArt.OrderArrow + 1, (Vector2)transform.position + dir * 0.22f, new Vector2(0.16f, 0.2f));
        tip.transform.rotation = transform.rotation;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        life -= dt;
        if (life <= 0f) { Destroy(gameObject); return; }

        float step = speed * dt;
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;

        int n = Physics2D.Raycast(transform.position, dir, filter, hits, step + 0.15f);
        for (int i = 0; i < n; i++)
        {
            Collider2D col = hits[i].collider;
            if (col == null) continue;
            if (owner != null && col.transform.IsChildOf(owner.transform)) continue;

            CoopHealth hp = col.GetComponentInParent<CoopHealth>();
            if (hp != null) PolarityDamage.Hurt(hp, damageFraction);
            Destroy(gameObject);
            return;
        }

        transform.position += (Vector3)(dir * step);
    }
}
