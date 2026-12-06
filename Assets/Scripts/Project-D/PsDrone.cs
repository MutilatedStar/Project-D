using Ilumisoft.HealthSystem;
using UnityEngine;

/// <summary>
/// A MOVING HAZARD for the Polarity Shift rooms: a drone that flies back and forth along a path and hurts any player it touches.
/// Put it on an object with a SpriteRenderer (the room scene already does). It is a child of the stage, and "Path" is in the parent's
/// local space (one cell = one unit), so the whole stage can sit anywhere in the scene.
///
///   Path          the points it flies between. Ping-Pong (default) goes there and back, Loop goes round and starts over.
///   Speed         world units per second.
///   Hit Radius    how close a player has to be.
///   Damage        the MEDIUM damage: scaled by the difficulty like every trap (TrapDamage), so Easy x0.5, Hard x2.
///   Hit Cooldown  seconds before it can hurt again.
/// A jumping player is never hit. It waits while the game is paused, and starts over when the floor is restarted or changed.
/// </summary>
public class PsDrone : MonoBehaviour
{
    [Header("Flight")]
    [Tooltip("The points it flies between, in the parent's local space (one cell = one unit).")]
    [SerializeField] private Vector2[] path = new Vector2[0];
    [Tooltip("ON: goes round the path and starts over. OFF: goes there and back.")]
    [SerializeField] private bool loop = false;
    [SerializeField, Min(0.1f)] private float speed = 2f;
    [Tooltip("Flip the sprite to face the way it is flying.")]
    [SerializeField] private bool faceDirection = true;

    [Header("Hurting")]
    [SerializeField, Min(0.05f)] private float hitRadius = 0.5f;
    [Tooltip("The MEDIUM damage. The difficulty scale is applied when it hits.")]
    [SerializeField, Min(0f)] private float damage = 12f;
    [SerializeField, Min(0.1f)] private float hitCooldown = 0.9f;
    [SerializeField] private bool logHits = false;

    private int index = 1;
    private int step = 1;
    private float cooldown;
    private SpriteRenderer sprite;

    private void Awake()
    {
        sprite = GetComponentInChildren<SpriteRenderer>();
    }

    private void OnEnable()
    {
        FloorController.FloorChanged += HandleFloorChanged;
        FloorManager.OnFloorRestarted += HandleFloorRestarted;
        ResetFlight();
    }

    private void OnDisable()
    {
        FloorController.FloorChanged -= HandleFloorChanged;
        FloorManager.OnFloorRestarted -= HandleFloorRestarted;
    }

    private void HandleFloorChanged(int floor) { ResetFlight(); }
    private void HandleFloorRestarted() { ResetFlight(); }

    private void ResetFlight()
    {
        index = 1;
        step = 1;
        cooldown = 0f;
        if (path != null && path.Length > 0)
        {
            transform.localPosition = new Vector3(path[0].x, path[0].y, transform.localPosition.z);
        }
    }

    private void Update()
    {
        if (TrapBase.Paused || path == null || path.Length < 2) return;

        Vector2 here = transform.localPosition;
        Vector2 target = path[Mathf.Clamp(index, 0, path.Length - 1)];
        Vector2 next = Vector2.MoveTowards(here, target, speed * Time.deltaTime);

        if (faceDirection && sprite != null && Mathf.Abs(target.x - here.x) > 0.01f)
        {
            sprite.flipX = target.x < here.x;
        }

        transform.localPosition = new Vector3(next.x, next.y, transform.localPosition.z);

        if ((next - target).sqrMagnitude < 0.0001f) Advance();

        cooldown -= Time.deltaTime;
        if (cooldown <= 0f) TryHurt();
    }

    private void Advance()
    {
        if (loop)
        {
            index = (index + 1) % path.Length;
            return;
        }

        index += step;
        if (index >= path.Length) { step = -1; index = path.Length - 2; }
        else if (index < 0) { step = 1; index = 1; }
    }

    private void TryHurt()
    {
        float limit = hitRadius * hitRadius;
        Vector2 me = transform.position;

        for (int n = 1; n <= TrapPlayers.MaxPlayers; n++)
        {
            CoopHealth p = CoopHealth.Get(n);
            if (!TrapPlayers.CanBeHurt(p)) continue;

            if (((Vector2)p.transform.position - me).sqrMagnitude > limit) continue;

            TrapDamage.Hurt(p, damage, "a drone", logHits);
            cooldown = hitCooldown;
            return;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.8f);
        Transform parent = transform.parent;
        for (int i = 0; path != null && i < path.Length; i++)
        {
            Vector3 a = parent != null ? parent.TransformPoint(path[i]) : (Vector3)path[i];
            Gizmos.DrawWireSphere(a, 0.2f);
            if (i + 1 < path.Length)
            {
                Vector3 b = parent != null ? parent.TransformPoint(path[i + 1]) : (Vector3)path[i + 1];
                Gizmos.DrawLine(a, b);
            }
        }
        Gizmos.DrawWireSphere(transform.position, hitRadius);
    }
}
