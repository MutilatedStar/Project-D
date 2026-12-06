using Ilumisoft.HealthSystem;
using UnityEngine;

/// <summary>
/// A VENT TRAP for the Polarity Shift rooms. It is a TrapBase, so it runs the same cycle as the arrow and laser traps:
///
///     wait (Interval)  ->  warning (the vent glows)  ->  burst (Burst Seconds, hurts everybody within Radius)  ->  wait again
///
/// and it already pauses with the menus, starts over on a floor restart, and can be limited to some floors ("Active On Floors").
/// Use the colours to make it a flame vent (orange) or a shock node (cyan). The damage is the MEDIUM damage, scaled by the difficulty
/// (TrapDamage), and a jumping player is never hit.
/// </summary>
public class PsPulseVent : TrapBase
{
    [Header("Pulse Vent")]
    [SerializeField, Min(0.1f)] private float burstSeconds = 0.9f;
    [Tooltip("World units around the vent that the burst reaches.")]
    [SerializeField, Min(0.1f)] private float radius = 1.4f;
    [Tooltip("The MEDIUM damage of one hit. The difficulty scale is applied when it hits.")]
    [SerializeField, Min(0f)] private float damage = 12f;
    [Tooltip("Seconds between hits while the burst lasts.")]
    [SerializeField, Min(0.1f)] private float hitEvery = 0.45f;
    [SerializeField] private SpriteRenderer visual;
    [SerializeField] private Color idleColor = new Color(1f, 1f, 1f, 0.6f);
    [SerializeField] private Color warnColor = new Color(1f, 0.85f, 0.3f, 1f);
    [SerializeField] private Color burstColor = new Color(1f, 0.3f, 0.1f, 1f);

    private float hitTimer;

    protected override float FireSeconds { get { return burstSeconds; } }

    protected override void OnWarnBegin() { Paint(warnColor); }

    protected override void OnWarnTick(float progress01)
    {
        // blinks faster as the burst gets closer
        float blink = Mathf.Sin(progress01 * progress01 * 40f) * 0.5f + 0.5f;
        Paint(Color.Lerp(idleColor, warnColor, blink));
    }

    protected override void OnFireBegin()
    {
        Paint(burstColor);
        hitTimer = 0f;
        Hit();
    }

    protected override void OnFireTick(float deltaTime)
    {
        hitTimer -= deltaTime;
        if (hitTimer > 0f) return;

        hitTimer = hitEvery;
        Hit();
    }

    protected override void OnFireEnd() { Paint(idleColor); }

    protected override void ClearEffects() { Paint(idleColor); }

    private void Hit()
    {
        float limit = radius * radius;
        Vector2 here = transform.position;

        for (int n = 1; n <= TrapPlayers.MaxPlayers; n++)
        {
            CoopHealth p = CoopHealth.Get(n);
            if (!TrapPlayers.CanBeHurt(p)) continue;
            if (((Vector2)p.transform.position - here).sqrMagnitude > limit) continue;

            TrapDamage.Hurt(p, damage, "a pulse vent", logEvents);
        }
    }

    private void Paint(Color color)
    {
        if (visual != null) visual.color = color;
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        Gizmos.color = new Color(1f, 0.3f, 0.1f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
