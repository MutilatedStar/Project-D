using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A metal crate the magnetic pulse can move. Everything physical is set up here in code (so a crate built by a room and a crate placed by hand behave the same):
/// a dynamic Rigidbody2D with no gravity and no rotation, continuous collision, a slippery (zero friction, zero bounce) collider a little smaller than a tile so it
/// glides through one-tile gaps and slides out of corners instead of sticking in them.
///
/// Crates register themselves in MagneticCrate.All. The pulse, the pressure plates and anything else that needs "every crate" read that list, so several crates
/// work side by side with no extra wiring and no physics queries.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
[DisallowMultipleComponent]
public class MagneticCrate : MonoBehaviour
{
    public static readonly List<MagneticCrate> All = new List<MagneticCrate>();

    [Tooltip("Linear damping: how quickly the crate comes to rest once the pulse stops. Higher = stops sooner.")]
    [SerializeField] private float damping = 3.5f;
    [Tooltip("Speed cap. Together with Continuous collision this stops a crate tunnelling through a wall.")]
    [SerializeField] private float maxSpeed = 12f;
    [SerializeField] private float mass = 1f;

    private Rigidbody2D body;
    private SpriteRenderer glow;
    private float glowLeft;
    private Color glowColor = Color.white;

    public Vector2 Position { get { return body != null ? body.position : (Vector2)transform.position; } }
    public Vector2 Velocity { get { return body != null ? PolarityPhysics.GetVelocity(body) : Vector2.zero; } }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Dynamic;
        body.gravityScale = 0f;
        body.mass = mass;
        body.constraints = RigidbodyConstraints2D.FreezeRotation;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.sleepMode = RigidbodySleepMode2D.NeverSleep;
        PolarityPhysics.SetDamping(body, damping);

        Collider2D[] colliders = GetComponents<Collider2D>();
        PhysicsMaterial2D slippery = new PhysicsMaterial2D("Crate Slippery");
        slippery.friction = 0f;
        slippery.bounciness = 0f;
        for (int i = 0; i < colliders.Length; i++) colliders[i].sharedMaterial = slippery;

        Transform g = transform.Find("Glow");
        if (g != null) glow = g.GetComponent<SpriteRenderer>();
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    /// <summary>
    /// Called by the pulse every physics step while a pulse is on. Steers the crate toward a desired velocity with a force
    /// (a proportional controller: force = mass x gain x velocity error), so the crate still moves and collides through the physics engine.
    /// </summary>
    public void Steer(Vector2 desiredVelocity, float gain, Color tint)
    {
        if (body == null) return;
        float dt = Mathf.Max(Time.fixedDeltaTime, 0.0001f);
        float g = Mathf.Min(gain, 0.9f / dt);   // never ask for more than one step's worth of correction
        Vector2 error = desiredVelocity - PolarityPhysics.GetVelocity(body);
        body.AddForce(error * (body.mass * g), ForceMode2D.Force);

        glowColor = tint;
        glowLeft = 0.2f;
    }

    private void FixedUpdate()
    {
        Vector2 v = PolarityPhysics.GetVelocity(body);
        float sp = v.magnitude;
        if (sp > maxSpeed) PolarityPhysics.SetVelocity(body, v * (maxSpeed / sp));
    }

    private void Update()
    {
        if (glow == null) return;
        glowLeft = Mathf.Max(0f, glowLeft - Time.deltaTime);
        Color c = glowColor;
        c.a = Mathf.Clamp01(glowLeft / 0.2f) * 0.85f;
        glow.color = c;
    }
}
