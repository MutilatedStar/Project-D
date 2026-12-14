using System.Collections.Generic;
using Ilumisoft.HealthSystem;
using UnityEngine;

/// <summary>
/// PULSE WAVE (built by SwordController; nothing to add by hand). It replaces the old Pulse Beam.
///
///   A ring of energy that opens out from the player in every direction. Each wave has its own fixed size.
///
///     TAP the attack button   (let go before Hold Threshold seconds) a small, quick wave: a short reach, a light hit and a small shove.
///     HOLD the attack button  (keep it down for Hold Threshold seconds, then let go) the BIG wave: a much longer reach, a heavy hit and a
///                             hard shove. It also PUSHES crates and blocks away from the player (anything with a ToolInteractable that
///                             allows it, or on the Interactable Mask layers).
///                             While you hold, the bar under the slot fills up. Letting go early gives the small wave.
///
///   A wave hurts every foe (and every drone, and with PVP on the other player) the ring passes over, each only once per wave.
///   DRONES also follow the robot's polarity (MagneticPulse): with ATTRACT on when the wave is sent, the ring pulls a drone in toward the
///   player; with REPEL on (or no MagneticPulse in the scene) it shoves the drone away. The distance is the wave's own Knockback.
///   Walls stop it: nothing behind a wall is hit. The wave keeps opening out if you switch to another tool.
///   After a wave the tool needs its cooldown before the next one.
/// </summary>
public class PulseWaveTool : PlayerTool
{
    [System.Serializable]
    public class Settings : ToolSettings
    {
        public Settings()
        {
            toolName = "Pulse Wave";
            shortLabel = "WAVE";
            color = new Color(0.85f, 0.5f, 1f);
        }

        [Header("Tap / Hold")]
        [Tooltip("Hold the attack button this many seconds and then let go for the big wave. Let go sooner and you get the small wave.")]
        [Min(0.05f)] public float holdThreshold = 0.45f;
        [Tooltip("Seconds before you can send another wave after the small one.")]
        [Min(0f)] public float tapCooldown = 0.45f;
        [Tooltip("Seconds before you can send another wave after the big one.")]
        [Min(0f)] public float cooldown = 1.1f;

        [Header("Small wave (tap)")]
        [Tooltip("How far the ring opens out, in Unity units.")]
        [Min(0.5f)] public float tapRadius = 2.6f;
        [Tooltip("How long the ring takes to open out.")]
        [Min(0.05f)] public float tapSeconds = 0.35f;
        [Tooltip("Damage of the single hit it does to everything the ring passes over.")]
        [Min(0f)] public float tapDamage = 6f;
        [Tooltip("How far it shoves a foe, in Unity units.")]
        [Min(0f)] public float tapKnockback = 0.4f;

        [Header("Big wave (hold)")]
        [Min(0.5f)] public float holdRadius = 5f;
        [Min(0.05f)] public float holdSeconds = 0.6f;
        [Min(0f)] public float holdDamage = 16f;
        [Min(0f)] public float holdKnockback = 1.1f;
        [Tooltip("ON: the big wave pushes crates and blocks away from the player (objects with a ToolInteractable that allows it, or on the Interactable Mask).")]
        public bool pushObjects = true;
        [Tooltip("The speed the big wave gives a pushed object (Unity units per second). The object's own drag slows it down again.")]
        [Min(0f)] public float pushSpeed = 7f;

        [Header("Drones")]
        [Tooltip("Attract only: a drone that is pulled in is never dragged closer than this to the middle of the wave, so it stops short of the player instead of landing on them.")]
        [Min(0f)] public float pullStopDistance = 1.2f;

        [Header("Look")]
        public Color waveColor = new Color(0.85f, 0.5f, 1f);
        public Color glowColor = new Color(0.95f, 0.8f, 1f);
    }

    private const int MaxWaves = 3;
    private const float StartRadius = 0.3f;

    // One ring that is opening out. The sets remember who it has already hit, so nothing is hit twice by the same wave.
    private sealed class Wave
    {
        public bool active;
        public bool strong;
        public Vector2 origin;
        public float lift;      // how high the player was drawn when it was sent: the ring is drawn there, the hits stay on the ground spot
        public float age;
        public float duration;
        public float maxRadius;
        public float radius;
        public float damage;
        public float knockback;
        public bool push;
        public bool pull;   // sent while the robot was on Attract: drones are pulled in instead of shoved away

        public readonly HashSet<FoeController> foes = new HashSet<FoeController>();
        public readonly HashSet<CoopHealth> players = new HashSet<CoopHealth>();
        public readonly HashSet<PsDrone> drones = new HashSet<PsDrone>();
        public readonly HashSet<Rigidbody2D> pushed = new HashSet<Rigidbody2D>();

        public GameObject root;
        public SpriteRenderer ring;
        public SpriteRenderer glow;

        public void Begin(Vector2 from, bool isStrong, float seconds, float reach, float hurt, float shove, bool shoveObjects, bool pullDrones)
        {
            active = true;
            strong = isStrong;
            origin = from;
            age = 0f;
            duration = Mathf.Max(0.05f, seconds);
            maxRadius = reach;
            radius = StartRadius;
            damage = hurt;
            knockback = shove;
            push = shoveObjects;
            pull = pullDrones;
            foes.Clear();
            players.Clear();
            drones.Clear();
            pushed.Clear();
        }
    }

    private readonly Settings s;
    private PlayerView view;
    private PlayerView View { get { return view ?? (view = new PlayerView(owner.gameObject)); } }
    private readonly Wave[] waves = new Wave[MaxWaves];

    private bool charging;
    private float chargeTime;
    private float cooldownLeft;
    private float cooldownTotal;

    private readonly Collider2D[] overlap = new Collider2D[32];
    private readonly Collider2D[] objectOverlap = new Collider2D[24];
    private readonly RaycastHit2D[] rayHits = new RaycastHit2D[8];

    public PulseWaveTool(SwordController owner, Settings settings) : base(owner, settings)
    {
        s = settings;
        for (int i = 0; i < waves.Length; i++) waves[i] = new Wave();
    }

    public override ToolKind Kind { get { return ToolKind.PulseWave; } }

    // No switching tools while the attack button is down charging a wave.
    public override bool IsBusy { get { return charging; } }

    // Fills up while you hold toward the big wave, then stays full.
    public override float ChargeFraction
    {
        get { return charging ? Mathf.Clamp01(chargeTime / Mathf.Max(0.05f, s.holdThreshold)) : 0f; }
    }

    public override float CooldownFraction
    {
        get { return cooldownTotal > 0f ? Mathf.Clamp01(cooldownLeft / cooldownTotal) : 0f; }
    }

    // ------------------------------------------------------------ every frame

    // Cooldown and the opening rings run whether or not the tool is in the player's hand.
    public override void TickAlways(float dt)
    {
        if (cooldownLeft > 0f) cooldownLeft = Mathf.Max(0f, cooldownLeft - dt);

        for (int i = 0; i < waves.Length; i++)
        {
            if (waves[i].active) AdvanceWave(waves[i], dt);
        }
    }

    // Switching away drops a charge that was building (nothing is fired); waves already out keep going.
    public override void OnUnequipped() { charging = false; chargeTime = 0f; }

    public override void Cancel()
    {
        charging = false;
        chargeTime = 0f;
        for (int i = 0; i < waves.Length; i++)
        {
            if (waves[i].active) EndWave(waves[i]);
        }
    }

    public override void DestroyVisuals()
    {
        Cancel();
        for (int i = 0; i < waves.Length; i++)
        {
            if (waves[i].root != null) Object.Destroy(waves[i].root);
            waves[i].root = null;
            waves[i].ring = null;
            waves[i].glow = null;
        }
    }

    public override void TickEquipped(float dt)
    {
        if (!charging)
        {
            if (!owner.AttackPressedNow || cooldownLeft > 0f) return;
            charging = true;
            chargeTime = 0f;
        }

        chargeTime += dt;

        // Let go (or a one-frame tap, where the button is already up this frame): the wave goes out now.
        if (!owner.AttackHeldNow)
        {
            Release();
        }
    }

    private void Release()
    {
        bool strong = chargeTime >= s.holdThreshold;
        charging = false;
        chargeTime = 0f;

        Wave w = FreeWave();
        w.Begin((Vector2)owner.HandGround,
                strong,
                strong ? s.holdSeconds : s.tapSeconds,
                strong ? s.holdRadius : s.tapRadius,
                Damage(strong ? s.holdDamage : s.tapDamage),
                strong ? s.holdKnockback : s.tapKnockback,
                strong && s.pushObjects,
                RobotIsAttracting());
        w.lift = View.Height;
        View.Report("Pulse Wave");

        cooldownTotal = Cooldown(strong ? s.cooldown : s.tapCooldown);
        cooldownLeft = cooldownTotal;
    }

    // A wave that is not in use, or (with every slot busy, which only very short cooldowns can cause) the oldest one.
    private Wave FreeWave()
    {
        Wave oldest = waves[0];
        for (int i = 0; i < waves.Length; i++)
        {
            if (!waves[i].active) return waves[i];
            if (waves[i].age > oldest.age) oldest = waves[i];
        }
        return oldest;
    }

    // ------------------------------------------------------------ the ring

    private void AdvanceWave(Wave w, float dt)
    {
        w.age += dt;
        float k = Mathf.Clamp01(w.age / w.duration);
        float eased = 1f - (1f - k) * (1f - k);   // opens fast, then slows down
        w.radius = Mathf.Lerp(StartRadius, w.maxRadius, eased);

        HurtFoes(w);
        HurtDrones(w);
        if (PvpMode.Enabled) HurtPlayers(w);
        if (w.push) PushObjects(w);

        if (k >= 1f) EndWave(w);
    }

    private void EndWave(Wave w)
    {
        w.active = false;
        w.foes.Clear();
        w.players.Clear();
        w.drones.Clear();
        w.pushed.Clear();
        if (w.ring != null) w.ring.enabled = false;
        if (w.glow != null) w.glow.enabled = false;
    }

    private void HurtFoes(Wave w)
    {
        int count = Physics2D.OverlapCircle(w.origin, w.radius, owner.FoeFilter, overlap);
        for (int i = 0; i < count; i++)
        {
            Collider2D c = overlap[i];
            if (c == null || c.transform.IsChildOf(owner.transform)) continue;

            FoeController foe = c.GetComponentInParent<FoeController>();
            if (foe == null || foe.IsDead || w.foes.Contains(foe)) continue;

            // Checked once: a foe behind a wall when the ring reaches it is not hit by this wave.
            w.foes.Add(foe);
            Vector2 where = foe.Center;
            if (Blocked(w.origin, where)) continue;

            owner.DamageFoe(foe, w.damage, PushDirection(w.origin, where), w.knockback);
        }
    }

    // Drones are flown by script and have no collider, so they are found through PsDrone.All.
    private void HurtDrones(Wave w)
    {
        for (int i = PsDrone.All.Count - 1; i >= 0; i--)
        {
            PsDrone drone = PsDrone.All[i];
            if (drone == null || !drone.IsAlive || w.drones.Contains(drone)) continue;

            Vector2 where = drone.Center;
            if (Vector2.Distance(w.origin, where) - drone.BodyRadius > w.radius) continue;

            w.drones.Add(drone);
            if (Blocked(w.origin, where)) continue;

            Vector2 away = PushDirection(w.origin, where);
            if (w.pull)
            {
                // Pulled toward the middle of the wave, but never closer than Pull Stop Distance, so it cannot be dragged onto the player.
                float room = Mathf.Max(0f, Vector2.Distance(w.origin, where) - s.pullStopDistance);
                drone.TakeHit(w.damage, -away, Mathf.Min(w.knockback, room));
            }
            else
            {
                drone.TakeHit(w.damage, away, w.knockback);
            }
        }
    }

    // The robot's polarity when the wave is sent decides the whole wave. No MagneticPulse in the scene = plain shove away.
    private static bool RobotIsAttracting()
    {
        MagneticPulse robot = MagneticPulse.Instance;
        return robot != null && robot.Polarity == PolarityMode.Attract;
    }

    // PVP: with PvpMode on, the ring also hurts the OTHER player. Off = players can never hurt each other.
    private void HurtPlayers(Wave w)
    {
        for (int i = 0; i < CoopHealth.Players.Count; i++)
        {
            CoopHealth other = CoopHealth.Players[i];
            if (other == null || !other.IsAlive || w.players.Contains(other)) continue;
            if (!PvpMode.CanHurt(owner.PlayerNo, other.PlayerNumber)) continue;

            Collider2D body = owner.PvpColliderOf(other);
            Vector2 center = body != null ? (Vector2)body.bounds.center : (Vector2)other.transform.position;
            Vector2 nearest = body != null ? body.ClosestPoint(w.origin) : center;
            if (Vector2.Distance(w.origin, nearest) > w.radius) continue;

            w.players.Add(other);
            if (Blocked(w.origin, center)) continue;

            owner.PvpTryHurt(other, w.damage, PushDirection(w.origin, center), w.knockback);
        }
    }

    // The big wave gives crates and blocks a push away from the player. Only physics objects that move (Dynamic) are pushed, once per wave.
    private void PushObjects(Wave w)
    {
        int count = Physics2D.OverlapCircle(w.origin, w.radius, owner.SolidFilter, objectOverlap);
        for (int i = 0; i < count; i++)
        {
            Collider2D c = objectOverlap[i];
            if (c == null) continue;

            ToolInteractable marker;
            Transform root = owner.FindInteractable(c, false, out marker);
            if (root == null || (marker != null && marker.IsHeld)) continue;

            Rigidbody2D rb = c.attachedRigidbody != null ? c.attachedRigidbody : root.GetComponent<Rigidbody2D>();
            if (rb == null || rb.bodyType != RigidbodyType2D.Dynamic || w.pushed.Contains(rb)) continue;

            w.pushed.Add(rb);
            Vector2 away = PushDirection(w.origin, rb.position);
            rb.AddForce(away * (s.pushSpeed * rb.mass), ForceMode2D.Impulse);
        }
    }

    private static Vector2 PushDirection(Vector2 from, Vector2 to)
    {
        Vector2 d = to - from;
        return d.sqrMagnitude > 0.0001f ? d.normalized : Vector2.up;
    }

    // Is solid scenery between the player and this point? Foes, players and objects the tools may move don't count as walls.
    private bool Blocked(Vector2 from, Vector2 to)
    {
        Vector2 d = to - from;
        float distance = d.magnitude;
        if (distance < 0.05f) return false;

        int count = Physics2D.Raycast(from, d / distance, owner.SolidFilter, rayHits, distance);
        for (int i = 0; i < count; i++)
        {
            Collider2D c = rayHits[i].collider;
            if (c != null && owner.IsWall(c, false)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------ look

    public override void LateTickAlways()
    {
        for (int i = 0; i < waves.Length; i++)
        {
            Wave w = waves[i];
            if (!w.active)
            {
                if (w.ring != null && w.ring.enabled) w.ring.enabled = false;
                if (w.glow != null && w.glow.enabled) w.glow.enabled = false;
                continue;
            }

            if (w.root == null) BuildVisual(w);
            View.KeepOnTop(w.root);   // above every level's tiles

            float k = Mathf.Clamp01(w.age / w.duration);
            float size = w.radius * 2f;   // the ring and circle sprites are one unit across at scale 1
            Vector3 position = new Vector3(w.origin.x, w.origin.y + w.lift, owner.transform.position.z);

            Color ringColor = s.waveColor;
            ringColor.a = (w.strong ? 0.95f : 0.8f) * (1f - k * k);
            Color glowColor = s.glowColor;
            glowColor.a = (w.strong ? 0.22f : 0.14f) * (1f - k);

            w.root.transform.position = position;
            w.root.transform.localScale = new Vector3(size, size, 1f);
            w.ring.enabled = true;
            w.ring.color = ringColor;
            w.glow.enabled = true;
            w.glow.color = glowColor;
        }
    }

    private static void BuildVisual(Wave w)
    {
        w.root = new GameObject("PulseWave");

        GameObject glowObject = new GameObject("Glow");
        glowObject.transform.SetParent(w.root.transform, false);
        w.glow = glowObject.AddComponent<SpriteRenderer>();
        w.glow.sprite = PolarityArt.Circle;
        w.glow.sortingOrder = 0;
        w.glow.enabled = false;

        GameObject ringObject = new GameObject("Ring");
        ringObject.transform.SetParent(w.root.transform, false);
        w.ring = ringObject.AddComponent<SpriteRenderer>();
        w.ring.sprite = PolarityArt.Ring;
        w.ring.sortingOrder = 1;   // over the glow
        w.ring.enabled = false;
    }
}
