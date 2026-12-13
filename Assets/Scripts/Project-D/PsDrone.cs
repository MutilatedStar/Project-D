using System.Collections;
using System.Collections.Generic;
using Ilumisoft.HealthSystem;
using UnityEngine;

/// <summary>
/// A MOVING HAZARD for the Polarity Shift rooms: a drone that patrols a path, SPOTS a player, chases them and hurts them on contact.
/// The player can DESTROY it with the sword or the Pulse Wave. Put it on an object with a SpriteRenderer (the room scene already does).
/// It is a child of the stage, and "Path" is in the parent's local space (one cell = one unit), so the whole stage can sit anywhere.
///
///   Path / Loop / Speed      the patrol. Ping-Pong (default) goes there and back, Loop goes round and starts over.
///   Hit Radius               how close a player's body has to be to the drone's centre to be hurt (measured to the player's collider,
///                            not to their pivot, so touching the drone is enough).
///   Damage                   the MEDIUM damage: scaled by the difficulty like every trap (TrapDamage), so Easy x0.5, Hard x2.
///   Hit Cooldown             seconds before it can hurt again.
///
///   Chase Players            ON: when a player comes within Spot Radius (and nothing solid is in between) the drone leaves its path,
///                            turns red and flies at them at Chase Speed. It gives up after Lose Seconds without seeing them, when they
///                            get further than Lose Radius, or when it has been pulled further than Leash Radius from its path,
///                            then flies back to the patrol.
///   Destroyable / Health     the sword and the Pulse Wave take Health off it (PsDrone.All is how the tools find drones: they have no
///                            collider). At 0 it bursts and is gone until the floor is restarted or changed.
///
/// A jumping player is never hit (but can still be spotted). It waits while the game is paused.
/// </summary>
public class PsDrone : MonoBehaviour
{
    /// <summary>Every drone that is switched on. The sword and the Pulse Wave look here, because a drone is flown by script and has no collider.</summary>
    public static readonly List<PsDrone> All = new List<PsDrone>();

    [Header("Flight")]
    [Tooltip("The points it flies between, in the parent's local space (one cell = one unit).")]
    [SerializeField] private Vector2[] path = new Vector2[0];
    [Tooltip("ON: goes round the path and starts over. OFF: goes there and back.")]
    [SerializeField] private bool loop = false;
    [SerializeField, Min(0.1f)] private float speed = 2f;
    [Tooltip("Flip the sprite to face the way it is flying.")]
    [SerializeField] private bool faceDirection = true;

    [Header("Hurting")]
    [Tooltip("Reach around the drone's centre. A player is hit when their collider comes this close.")]
    [SerializeField, Min(0.05f)] private float hitRadius = 0.5f;
    [Tooltip("The MEDIUM damage. The difficulty scale is applied when it hits.")]
    [SerializeField, Min(0f)] private float damage = 12f;
    [SerializeField, Min(0.1f)] private float hitCooldown = 0.9f;
    [SerializeField] private bool logHits = false;

    [Header("Spotting and chasing")]
    [Tooltip("ON: the drone leaves its path and chases a player it spots.")]
    [SerializeField] private bool chasePlayers = true;
    [Tooltip("How far away a player is spotted (world units).")]
    [SerializeField, Min(0.5f)] private float spotRadius = 5f;
    [Tooltip("A chased player further away than this is lost.")]
    [SerializeField, Min(0.5f)] private float loseRadius = 8f;
    [Tooltip("Flying speed while chasing (the patrol uses Speed).")]
    [SerializeField, Min(0.1f)] private float chaseSpeed = 3.4f;
    [Tooltip("The drone never goes further than this from its path while chasing, then it goes back.")]
    [SerializeField, Min(1f)] private float leashRadius = 9f;
    [Tooltip("Seconds it keeps flying at a player it can no longer see before giving up.")]
    [SerializeField, Min(0f)] private float loseSeconds = 1.5f;
    [Tooltip("Solid scenery must not be between the drone and the player for it to spot them.")]
    [SerializeField] private bool needLineOfSight = true;
    [Tooltip("Seconds between sight checks (the player search is not done every frame).")]
    [SerializeField, Min(0.05f)] private float sightInterval = 0.2f;
    [SerializeField] private Color alertColor = new Color(1f, 0.35f, 0.25f, 1f);

    [Header("Being destroyed")]
    [Tooltip("ON: the sword and the Pulse Wave can destroy it.")]
    [SerializeField] private bool destroyable = true;
    [Tooltip("Damage it takes before it is destroyed (the sword does 15 a hit by default).")]
    [SerializeField, Min(1f)] private float health = 30f;
    [Tooltip("How far a hit shoves it, in world units.")]
    [SerializeField, Min(0f)] private float hitKnockback = 0.35f;

    private const float FlashSeconds = 0.08f;
    private const float BurstSeconds = 0.3f;

    private int index = 1;
    private int step = 1;
    private float cooldown;
    private SpriteRenderer sprite;
    private Color baseColor = Color.white;

    private bool chasing;
    private CoopHealth target;
    private float lostTimer;
    private float sightTimer;
    private bool sightOk;

    private float healthLeft;
    private bool dead;
    private float flashTimer;

    private GameObject burstRing;

    private ContactFilter2D sightFilter;
    private int sightMaskLayer = -1;
    private readonly RaycastHit2D[] sightHits = new RaycastHit2D[8];

    /// <summary>Still flying (not destroyed).</summary>
    public bool IsAlive { get { return !dead; } }

    /// <summary>The middle of the drone's body in world space.</summary>
    public Vector2 Center
    {
        get { return sprite != null ? (Vector2)sprite.bounds.center : (Vector2)transform.position; }
    }

    /// <summary>How far a tool's reach has to extend past Center to touch the drone's body.</summary>
    public float BodyRadius { get { return Mathf.Max(0.25f, hitRadius * 0.6f); } }

    private void Awake()
    {
        sprite = GetComponentInChildren<SpriteRenderer>();
        if (sprite != null) baseColor = sprite.color;
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        FloorController.FloorChanged += HandleFloorChanged;
        FloorManager.OnFloorRestarted += HandleFloorRestarted;
        ResetFlight();
    }

    private void OnDisable()
    {
        All.Remove(this);
        FloorController.FloorChanged -= HandleFloorChanged;
        FloorManager.OnFloorRestarted -= HandleFloorRestarted;
        StopAllCoroutines();
        ClearBurst();
        if (sprite != null)
        {
            sprite.color = baseColor;
            sprite.enabled = true;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        All.Clear();
    }

    private void HandleFloorChanged(int floor) { ResetFlight(); }
    private void HandleFloorRestarted() { ResetFlight(); }

    // Back to the first path point, full health, calm. Also what brings a destroyed drone back on a restart / floor change.
    private void ResetFlight()
    {
        index = 1;
        step = 1;
        cooldown = 0f;
        chasing = false;
        target = null;
        lostTimer = 0f;
        sightTimer = 0f;
        sightOk = false;
        flashTimer = 0f;
        dead = false;
        healthLeft = health;

        StopAllCoroutines();
        ClearBurst();
        if (sprite != null)
        {
            sprite.enabled = true;
            sprite.color = baseColor;
        }

        if (path != null && path.Length > 0)
        {
            transform.localPosition = new Vector3(path[0].x, path[0].y, transform.localPosition.z);
        }
    }

    private void Update()
    {
        if (dead || TrapBase.Paused) return;

        float dt = Time.deltaTime;
        TickFlash(dt);

        if (chasePlayers) TickChase(dt);

        if (!chasing)
        {
            if (path == null || path.Length < 2) return;
            Patrol(dt);
        }

        cooldown -= dt;
        if (cooldown <= 0f) TryHurt();
    }

    // ------------------------------------------------------------ patrol

    private void Patrol(float dt)
    {
        Vector2 here = transform.localPosition;
        Vector2 goal = path[Mathf.Clamp(index, 0, path.Length - 1)];
        Vector2 next = Vector2.MoveTowards(here, goal, speed * dt);

        if (faceDirection && sprite != null && Mathf.Abs(goal.x - here.x) > 0.01f)
        {
            sprite.flipX = goal.x < here.x;
        }

        transform.localPosition = new Vector3(next.x, next.y, transform.localPosition.z);

        if ((next - goal).sqrMagnitude < 0.0001f) Advance();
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

    // ------------------------------------------------------------ spot and chase

    private void TickChase(float dt)
    {
        if (!chasing)
        {
            sightTimer -= dt;
            if (sightTimer > 0f) return;
            sightTimer = sightInterval;

            CoopHealth spotted = FindPlayerToChase();
            if (spotted == null) return;

            chasing = true;
            target = spotted;
            lostTimer = 0f;
            sightOk = true;
            if (sprite != null && flashTimer <= 0f) sprite.color = alertColor;
            return;
        }

        // Chasing: the target must still be there and in play, and the drone must not have strayed too far from its patrol.
        if (!TrapPlayers.InPlay(target) || TooFarFromPath())
        {
            StopChase();
            return;
        }

        Vector2 me = transform.position;
        Vector2 goal = TrapPlayers.BoundsOf(target).center;

        // Sight is only re-checked every sightInterval seconds, like the first spotting.
        sightTimer -= dt;
        if (sightTimer <= 0f)
        {
            sightTimer = sightInterval;
            sightOk = (goal - me).sqrMagnitude <= loseRadius * loseRadius && CanSee(me, goal);
        }

        if (sightOk) lostTimer = 0f;
        else
        {
            lostTimer += dt;
            if (lostTimer >= loseSeconds)
            {
                StopChase();
                return;
            }
        }

        Vector2 next = Vector2.MoveTowards(me, goal, chaseSpeed * dt);
        if (faceDirection && sprite != null && Mathf.Abs(goal.x - me.x) > 0.01f) sprite.flipX = goal.x < me.x;
        transform.position = new Vector3(next.x, next.y, transform.position.z);
    }

    private void StopChase()
    {
        chasing = false;
        target = null;
        lostTimer = 0f;
        sightTimer = sightInterval;
        if (sprite != null && flashTimer <= 0f) sprite.color = baseColor;
    }

    // The nearest player in play (jumping or not) inside Spot Radius that the drone can see, or null.
    private CoopHealth FindPlayerToChase()
    {
        float limit = spotRadius * spotRadius;
        Vector2 me = transform.position;
        CoopHealth best = null;
        float bestSqr = float.MaxValue;

        for (int n = 1; n <= TrapPlayers.MaxPlayers; n++)
        {
            CoopHealth p = CoopHealth.Get(n);
            if (!TrapPlayers.InPlay(p)) continue;

            Vector2 where = TrapPlayers.BoundsOf(p).center;
            float sqr = (where - me).sqrMagnitude;
            if (sqr > limit || sqr >= bestSqr) continue;
            if (!CanSee(me, where)) continue;

            best = p;
            bestSqr = sqr;
        }
        return best;
    }

    private bool TooFarFromPath()
    {
        if (path == null || path.Length == 0) return false;

        Transform parent = transform.parent;
        Vector2 me = transform.position;
        float limit = leashRadius * leashRadius;

        for (int i = 0; i < path.Length; i++)
        {
            Vector2 point = parent != null ? (Vector2)parent.TransformPoint(path[i]) : path[i];
            if ((point - me).sqrMagnitude <= limit) return false;
        }
        return true;
    }

    // Nothing solid (not a player, not a trigger) on the line between the drone and the player.
    private bool CanSee(Vector2 from, Vector2 to)
    {
        if (!needLineOfSight) return true;

        int layer = target != null ? target.gameObject.layer : gameObject.layer;
        if (sightMaskLayer != layer)
        {
            sightMaskLayer = layer;
            sightFilter = new ContactFilter2D();
            sightFilter.SetLayerMask(Physics2D.GetLayerCollisionMask(layer));
            sightFilter.useTriggers = false;
        }

        Vector2 delta = to - from;
        float distance = delta.magnitude;
        if (distance < 0.01f) return true;

        int count = Physics2D.Raycast(from, delta / distance, sightFilter, sightHits, distance);
        for (int i = 0; i < count; i++)
        {
            Collider2D c = sightHits[i].collider;
            if (c == null || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<CoopHealth>() != null) continue;
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------ hurting players

    // The drone's circle (Hit Radius around its centre) against the player's collider box: touching the drone is enough.
    private void TryHurt()
    {
        float limit = hitRadius * hitRadius;
        Vector2 me = Center;

        for (int n = 1; n <= TrapPlayers.MaxPlayers; n++)
        {
            CoopHealth p = CoopHealth.Get(n);
            if (!TrapPlayers.CanBeHurt(p)) continue;

            Bounds box = TrapPlayers.BoundsOf(p);
            Vector2 nearest = new Vector2(Mathf.Clamp(me.x, box.min.x, box.max.x), Mathf.Clamp(me.y, box.min.y, box.max.y));
            if ((nearest - me).sqrMagnitude > limit) continue;

            TrapDamage.Hurt(p, damage, "a drone", logHits);
            cooldown = hitCooldown;
            return;
        }
    }

    // ------------------------------------------------------------ being hit

    /// <summary>
    /// A tool hits the drone (the sword, the Pulse Wave). Takes health off it, shoves it a little (Hit Knockback) and makes it flash.
    /// Returns true if this hit destroyed it.
    /// </summary>
    public bool TakeHit(float amount, Vector2 pushDirection)
    {
        return TakeHit(amount, pushDirection, hitKnockback);
    }

    /// <summary>
    /// Same, but the tool decides how far the drone is moved along pushDirection (world units). The Pulse Wave uses this so it can
    /// push a drone away or pull it in, by its own knockback instead of the drone's Hit Knockback.
    /// </summary>
    public bool TakeHit(float amount, Vector2 pushDirection, float pushDistance)
    {
        if (!destroyable || dead || amount <= 0f) return false;

        healthLeft -= amount;

        if (pushDistance > 0f && pushDirection.sqrMagnitude > 0.0001f)
        {
            transform.position += (Vector3)(pushDirection.normalized * pushDistance);
        }

        // A drone that is hit has noticed whoever hit it: it is spotted next time the sight check runs.
        sightTimer = 0f;

        if (healthLeft <= 0f)
        {
            Destroyed();
            return true;
        }

        flashTimer = FlashSeconds;
        if (sprite != null) sprite.color = Color.white;
        return false;
    }

    private void TickFlash(float dt)
    {
        if (flashTimer <= 0f) return;
        flashTimer -= dt;
        if (flashTimer <= 0f && sprite != null) sprite.color = chasing ? alertColor : baseColor;
    }

    private void Destroyed()
    {
        dead = true;
        chasing = false;
        target = null;
        flashTimer = 0f;

        Vector2 where = Center;   // read before the renderer is switched off
        if (sprite != null)
        {
            sprite.color = baseColor;
            sprite.enabled = false;
        }
        StartCoroutine(Burst(where));
    }

    private void ClearBurst()
    {
        if (burstRing != null) Destroy(burstRing);
        burstRing = null;
    }

    // A ring that opens out where the drone was. It runs on this (still switched on) object, so a restart cleans it up.
    private IEnumerator Burst(Vector2 where)
    {
        ClearBurst();
        GameObject go = new GameObject("DroneBurst");
        burstRing = go;
        go.transform.position = new Vector3(where.x, where.y, transform.position.z);

        SpriteRenderer ring = go.AddComponent<SpriteRenderer>();
        ring.sprite = PolarityArt.Ring;
        if (sprite != null)
        {
            ring.sortingLayerID = sprite.sortingLayerID;
            ring.sortingOrder = sprite.sortingOrder + 1;
        }

        float t = 0f;
        while (t < BurstSeconds)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / BurstSeconds);
            float size = Mathf.Lerp(0.4f, hitRadius * 3.2f, k);
            go.transform.localScale = new Vector3(size, size, 1f);
            Color c = alertColor;
            c.a = 1f - k;
            ring.color = c;
            yield return null;
        }

        ClearBurst();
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
        Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, spotRadius);
    }
}
