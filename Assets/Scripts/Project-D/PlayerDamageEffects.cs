using System;
using UnityEngine;
using Cainos.PixelArtTopDown_Basic;
using Ilumisoft.HealthSystem;
using UnityEngine.Rendering;

/// <summary>
/// DAMAGE EFFECTS for the player: smoke and sparks that get worse as health goes down, plus a burst of sparks when the player dies.
/// Add it to the PLAYER (the object that has the health). Everything is built at runtime, so no prefabs, materials or textures are needed.
///
/// THE STAGES (all editable in the Stages list; the percent is how much health the player has LEFT):
///
///     80%   white smoke
///     50%   white smoke + sparks
///     30%   more sparks, thicker GRAY smoke
///     10%   thick BLACK smoke, lots of sparks
///
///   A stage is on while health is at or below its percent. When more than one fits, the lowest percent wins.
///   Add, remove or reorder stages as you like. Set a rate to 0 to leave that part out of a stage.
///
/// DEATH: when the health runs out, a burst of sparks flies out of the player. It is a separate object that is not a child of the
/// player, so it keeps playing even if your "blow up into bits" effect disables or destroys the player. It does not replace that effect, it plays with it.
///
/// TOGGLES (inspector, or from code): EffectsEnabled (everything), SmokeEnabled, SparksEnabled, DeathSparksEnabled.
/// TESTING: tick Override Health while the game runs and drag Test Percent to watch every stage without taking damage.
///
/// JUMPING: the effects ride along with TopDownJump. While the player is in the air they come out of the raised sprite (not the spot on the
/// ground) and are drawn exactly where the jumping sprite is drawn, one step above it, so smoke and sparks are never hidden under the jump.
/// The jump keeps its own top priority; this only reads its draw order and height, it never changes the jump. Turn it off with Follow Jump.
///
/// Needs a HealthComponent (Health, or whatever the player uses) on this object or a parent. Leave Health empty to find it by itself.
/// </summary>
[DefaultExecutionOrder(100)]   // after TopDownJump's LateUpdate, so the effects read this frame's height and draw order, not last frame's
[DisallowMultipleComponent]
[AddComponentMenu("Health System/Player Damage Effects")]
public class PlayerDamageEffects : MonoBehaviour
{
    [Serializable]
    public class DamageStage
    {
        public string label = "Stage";
        [Tooltip("This stage is on while the player has this much health or less (percent of max health).")]
        [Range(0f, 100f)] public float healthPercent = 80f;
        [Tooltip("Smoke puffs per second. 0 = no smoke in this stage.")]
        [Min(0f)] public float smokeRate = 3f;
        [Tooltip("How big each puff is, in world units.")]
        [Min(0.01f)] public float smokeSize = 0.35f;
        [Tooltip("Colour of the smoke. The alpha is how see-through it is.")]
        public Color smokeColor = new Color(1f, 1f, 1f, 0.55f);
        [Tooltip("Spark bursts per second. 0 = no sparks in this stage.")]
        [Min(0f)] public float sparkBursts = 0f;
        [Tooltip("How many sparks come out in each burst.")]
        [Min(0)] public int sparksPerBurst = 3;
    }

    // ------------------------------------------------------------ inspector

    [Header("Health")]
    [Tooltip("Leave empty to use the HealthComponent on this object (or a parent).")]
    [SerializeField] private HealthComponent health;

    [Header("Toggles")]
    [Tooltip("Master switch: off = no smoke, no sparks, no death sparks.")]
    [SerializeField] private bool effectsEnabled = true;
    [SerializeField] private bool smokeEnabled = true;
    [SerializeField] private bool sparksEnabled = true;
    [Tooltip("The burst of sparks when the player dies.")]
    [SerializeField] private bool deathSparksEnabled = true;
    [Tooltip("OFF: smoke and sparks stop when the health is empty (a downed player who can be revived stops smoking). ON: they keep going.")]
    [SerializeField] private bool effectsWhileDead = false;

    [Header("Damage stages (percent = health LEFT)")]
    public DamageStage[] stages =
    {
        new DamageStage { label = "Light smoke",  healthPercent = 80f, smokeRate = 3f,  smokeSize = 0.35f, smokeColor = new Color(1f, 1f, 1f, 0.55f),         sparkBursts = 0f, sparksPerBurst = 0 },
        new DamageStage { label = "Smoke + sparks", healthPercent = 50f, smokeRate = 5f,  smokeSize = 0.40f, smokeColor = new Color(0.95f, 0.95f, 0.95f, 0.6f), sparkBursts = 1f, sparksPerBurst = 3 },
        new DamageStage { label = "Gray smoke",   healthPercent = 30f, smokeRate = 8f,  smokeSize = 0.45f, smokeColor = new Color(0.55f, 0.55f, 0.55f, 0.65f), sparkBursts = 2f, sparksPerBurst = 5 },
        new DamageStage { label = "Black smoke",  healthPercent = 10f, smokeRate = 12f, smokeSize = 0.55f, smokeColor = new Color(0.07f, 0.07f, 0.07f, 0.8f),  sparkBursts = 3f, sparksPerBurst = 7 },
    };

    [Tooltip("How fast the smoke colour, size and amount change from one stage to the next. 0 = instant.")]
    [Min(0f)] public float blendSpeed = 3f;

    [Header("Smoke look")]
    [Tooltip("How long a puff lives (min, max) in seconds.")]
    public Vector2 smokeLifetime = new Vector2(0.9f, 1.6f);
    [Tooltip("How fast the smoke rises up the screen, in world units per second.")]
    [Min(0f)] public float smokeRise = 0.6f;
    [Tooltip("How far the smoke wanders sideways.")]
    [Min(0f)] public float smokeDrift = 0.15f;
    [Tooltip("How much bigger a puff gets by the end of its life (1 = stays the same).")]
    [Min(0.1f)] public float smokeGrowth = 2.2f;

    [Header("Spark look (damage sparks)")]
    [Tooltip("Each spark picks a colour between these two.")]
    public Color sparkColorA = new Color(1f, 0.55f, 0.1f, 1f);
    public Color sparkColorB = new Color(1f, 0.95f, 0.6f, 1f);
    public Vector2 sparkSpeed = new Vector2(1.5f, 3.5f);
    public Vector2 sparkLifetime = new Vector2(0.15f, 0.4f);
    [Min(0.005f)] public float sparkSize = 0.06f;
    [Tooltip("ON: sparks are drawn as short streaks in the direction they fly. OFF: round dots.")]
    public bool streakSparks = true;
    [Tooltip("How long the streaks are.")]
    [Min(0f)] public float streakLength = 0.05f;

    [Header("Death sparks")]
    [Min(0)] public int deathSparkCount = 40;
    public Vector2 deathSparkSpeed = new Vector2(3f, 8f);
    public Vector2 deathSparkLifetime = new Vector2(0.3f, 0.8f);
    [Min(0.005f)] public float deathSparkSize = 0.09f;

    [Header("Placement and size")]
    [Tooltip("Optional. The player's sprite. Used to put the effects on the drawn body (so they ride up with a jump) and to copy its Sorting Layer. Leave empty to find the first SpriteRenderer under the player: if that is the shadow, drag the body sprite here.")]
    [SerializeField] private SpriteRenderer playerSprite;
    [Tooltip("ON: the effects come out of the centre of the sprite. OFF: out of the player's pivot.")]
    public bool anchorToSprite = true;
    [Tooltip("Optional. The player's TopDownJump. Leave empty to find it on this object or a parent.")]
    [SerializeField] private TopDownJump jump;
    [Tooltip("ON: while the player jumps, the effects rise with the sprite and are drawn above the jumping sprite, on the jump's air layer. " +
             "OFF: they stay on the ground position and the normal layer.")]
    public bool followJump = true;
    [Tooltip("Moves where the effects come out, in world units (up = smoke from the head).")]
    public Vector2 offset = Vector2.zero;
    [Tooltip("Scales every size, speed and distance in this script at once.")]
    [Min(0.05f)] public float effectScale = 1f;

    [Header("Draw order")]
    [Tooltip("Sorting Layer NAME for the effects. Empty = the same Sorting Layer as the player's sprite (it follows if that changes, like when climbing a level). " +
             "While jumping with Follow Jump on, the jump's air layer is used instead, whatever is typed here.")]
    public string sortingLayer = "";
    [Tooltip("Added to the Order In Layer the player's sprite is drawn at (on the ground and in the air), or used as is on the ground when a Sorting Layer name is typed above.")]
    public int orderOffset = 1;

    [Header("Testing")]
    [Tooltip("ON: ignores the real health and uses Test Percent instead. 0 also fires the death sparks.")]
    public bool overrideHealth = false;
    [Range(0f, 100f)] public float testPercent = 100f;

    // ------------------------------------------------------------ toggles from code

    public bool EffectsEnabled { get { return effectsEnabled; } set { effectsEnabled = value; } }
    public bool SmokeEnabled { get { return smokeEnabled; } set { smokeEnabled = value; } }
    public bool SparksEnabled { get { return sparksEnabled; } set { sparksEnabled = value; } }
    public bool DeathSparksEnabled { get { return deathSparksEnabled; } set { deathSparksEnabled = value; } }

    // ------------------------------------------------------------ internals

    private ParticleSystem smokePS;
    private ParticleSystem sparkPS;
    private SortingGroup jumpGroup;   // the raised copy of the sprite TopDownJump draws while the player is in the air
    private float jumpGroupSearch;

    private float curSmokeRate;
    private float curSmokeSize = 0.35f;
    private Color curSmokeColor = Color.white;
    private float sparkTimer;
    private bool dead;
    private bool dirty = true;
    // Where the player was last drawn while alive: the death sparks come out there.
    private bool seen;
    private Vector3 seenAt;
    private int seenLayerId;
    private int seenOrder;
    private bool warnedLayer;

    // Generated once and shared, so the death sparks (which outlive the player) never lose their texture.
    private static Texture2D smokeTex, sparkTex;
    private static Material smokeMat, sparkMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        smokeTex = null;
        sparkTex = null;
        smokeMat = null;
        sparkMat = null;
    }

    // ------------------------------------------------------------ lifecycle

    private void Awake()
    {
        if (health == null) health = GetComponentInParent<HealthComponent>();
        if (health == null) Debug.LogWarning("PlayerDamageEffects on '" + name + "': no HealthComponent found. Drag one into Health, or use Override Health to test.", this);

        if (jump == null) jump = GetComponentInParent<TopDownJump>();
        if (playerSprite == null) playerSprite = FindBodySprite();

        smokePS = CreateSystem("Damage Smoke", transform, false, false);
        sparkPS = CreateSystem("Damage Sparks", transform, true, false);
    }

    private void OnEnable()
    {
        seen = false;
        // Subscribing (not only watching) means the death is caught the instant the health empties,
        // even if another script disables or destroys the player in that same frame.
        if (health != null) health.OnHealthEmpty += HandleHealthEmpty;
    }

    private void OnDisable()
    {
        if (health != null) health.OnHealthEmpty -= HandleHealthEmpty;
    }

    private void Start()
    {
        bool alive;
        Percent(out alive);
        dead = !alive;   // a player that starts empty does not "die" on the first frame
        FindJumpGroup();   // TopDownJump builds its sprite copy in its own Awake, so it exists by now
        ApplyLook();
        smokePS.Play();
        sparkPS.Play();
    }

    private void OnValidate()
    {
        dirty = true;
    }

    private void HandleHealthEmpty()
    {
        Die();
    }

    private void Die()
    {
        if (dead) return;
        dead = true;
        if (effectsEnabled && deathSparksEnabled) SpawnDeathSparks();
    }

    private void LateUpdate()
    {
        if (smokePS == null || sparkPS == null) return;

        if (dirty)
        {
            dirty = false;
            ApplyLook();
        }

        // ---- where the health is
        bool alive;
        float pct = Percent(out alive);

        if (!alive) Die();
        else dead = false;   // healed or revived: ready to die again

        bool active = effectsEnabled && (alive || effectsWhileDead);
        DamageStage stage = active ? PickStage(pct) : null;

        // ---- follow the player
        Vector3 pos = AnchorPosition();
        smokePS.transform.position = pos;
        sparkPS.transform.position = pos;
        ApplySorting();

        if (alive)
        {
            seen = true;
            seenAt = pos;
            GetSorting(out seenLayerId, out seenOrder);
        }

        // ---- smoke: eases between stages
        bool smokeOn = stage != null && smokeEnabled;
        float tRate = smokeOn ? stage.smokeRate : 0f;
        float tSize = stage != null ? stage.smokeSize : curSmokeSize;
        Color tColor = stage != null ? stage.smokeColor : curSmokeColor;

        // Smoke that has fully stopped starts the next time in its new stage's colour instead of fading in from the old one
        if (stage != null && curSmokeRate < 0.05f)
        {
            curSmokeColor = tColor;
            curSmokeSize = tSize;
        }

        float k = blendSpeed <= 0f ? 1f : 1f - Mathf.Exp(-blendSpeed * Time.deltaTime);
        curSmokeRate = Mathf.Lerp(curSmokeRate, tRate, k);
        curSmokeSize = Mathf.Lerp(curSmokeSize, tSize, k);
        curSmokeColor = Color.Lerp(curSmokeColor, tColor, k);

        ParticleSystem.MainModule smokeMain = smokePS.main;
        smokeMain.startColor = curSmokeColor;
        smokeMain.startSize = new ParticleSystem.MinMaxCurve(curSmokeSize * 0.75f * effectScale, curSmokeSize * effectScale);

        ParticleSystem.EmissionModule smokeEm = smokePS.emission;
        smokeEm.rateOverTime = curSmokeRate < 0.01f ? 0f : curSmokeRate;

        // ---- sparks: little bursts at random-ish intervals
        bool sparksOn = stage != null && sparksEnabled && stage.sparkBursts > 0f && stage.sparksPerBurst > 0;
        if (sparksOn)
        {
            sparkTimer -= Time.deltaTime;
            if (sparkTimer <= 0f)
            {
                sparkPS.Emit(stage.sparksPerBurst);
                sparkTimer = UnityEngine.Random.Range(0.5f, 1.5f) / stage.sparkBursts;
            }
        }
        else
        {
            sparkTimer = 0f;   // the first burst comes the moment sparks turn on
        }
    }

    // ------------------------------------------------------------ health

    private float Percent(out bool alive)
    {
        if (overrideHealth)
        {
            alive = testPercent > 0f;
            return testPercent;
        }

        if (health == null)
        {
            alive = true;
            return 100f;
        }

        alive = health.IsAlive;
        return health.MaxHealth > 0f ? Mathf.Clamp01(health.CurrentHealth / health.MaxHealth) * 100f : 0f;
    }

    // The stage with the lowest percent that the health is at or below
    private DamageStage PickStage(float pct)
    {
        DamageStage best = null;
        if (stages == null) return null;

        for (int i = 0; i < stages.Length; i++)
        {
            DamageStage s = stages[i];
            if (s == null || pct > s.healthPercent) continue;
            if (best == null || s.healthPercent < best.healthPercent) best = s;
        }
        return best;
    }

    // ------------------------------------------------------------ death

    private void SpawnDeathSparks()
    {
        if (deathSparkCount <= 0) return;

        // Not a child of the player: it keeps playing if the player is disabled or destroyed, and cleans itself up when done.
        ParticleSystem ps = CreateSystem("Death Sparks", null, true, true);
        // Another death script may already have switched off or moved the player (which drops the jump back to the ground layer),
        // so use the place and layer the player was last SEEN at.
        ps.transform.position = seen ? seenAt : AnchorPosition();

        ApplySparkLook(ps, deathSparkSpeed, deathSparkLifetime, deathSparkSize);

        ParticleSystem.EmissionModule em = ps.emission;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(deathSparkCount, 0, short.MaxValue)) });

        if (seen)
        {
            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.sortingLayerID = seenLayerId;
            r.sortingOrder = seenOrder;
        }
        else ApplySortingTo(ps);
        ps.Play();
    }

    [ContextMenu("Test death sparks")]
    private void TestDeathSparks()
    {
        if (Application.isPlaying) SpawnDeathSparks();
    }

    // ------------------------------------------------------------ position and sorting

    // The sprite the effects are centred on: the one on the player itself (what TopDownJump uses by default), otherwise the first one
    // below it that is not the jump's own raised copy or shadow.
    private SpriteRenderer FindBodySprite()
    {
        SpriteRenderer own = GetComponent<SpriteRenderer>();
        if (own != null) return own;

        SpriteRenderer[] all = GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].GetComponentInParent<SortingGroup>() != null && all[i].name == "JumpSprite") continue;
            if (all[i].name == "JumpShadow") continue;
            return all[i];
        }
        return null;
    }

    private void FindJumpGroup()
    {
        jumpGroup = null;
        if (jump == null) return;

        SortingGroup[] groups = jump.GetComponentsInChildren<SortingGroup>(true);
        for (int i = 0; i < groups.Length; i++)
        {
            if (groups[i].name != "JumpVisual") continue;
            jumpGroup = groups[i];
            return;
        }
    }

    // True while TopDownJump is showing its raised copy of the sprite (in a jump, or a fall).
    private bool JumpCopyShown()
    {
        if (!followJump || jump == null) return false;

        if (jumpGroup == null)
        {
            // Not found yet (it is made when the jump wakes up): look again about once a second
            jumpGroupSearch -= Time.deltaTime;
            if (jumpGroupSearch <= 0f)
            {
                jumpGroupSearch = 1f;
                FindJumpGroup();
            }
            if (jumpGroup == null) return false;
        }

        return jumpGroup.gameObject.activeInHierarchy;
    }

    private Vector3 AnchorPosition()
    {
        Vector3 p = transform.position;

        if (anchorToSprite && playerSprite != null && playerSprite.sprite != null)
        {
            // The middle of the sprite as drawn. Taken from the sprite itself, so it stays right while the renderer is switched off
            // (the jump hides it and draws a raised copy, and a blink also turns it off).
            Vector3 c = playerSprite.sprite.bounds.center;
            if (playerSprite.flipX) c.x = -c.x;
            if (playerSprite.flipY) c.y = -c.y;
            p = playerSprite.transform.TransformPoint(c);
        }

        // In the air the sprite is drawn higher than the body: come out of the sprite, not out of the spot on the ground
        if (followJump && jump != null) p.y += jump.Height;

        p.x += offset.x * effectScale;
        p.y += offset.y * effectScale;
        p.z = transform.position.z;
        return p;
    }

    private void GetSorting(out int layerId, out int order)
    {
        // While the jump draws its raised sprite, the effects use the very same layer, one step higher. That way they are over the
        // jumping sprite (and over whatever it flies over), and when two players jump, each keeps its own effects on top of itself.
        if (JumpCopyShown())
        {
            layerId = jumpGroup.sortingLayerID;
            order = jumpGroup.sortingOrder + orderOffset;
            return;
        }

        if (string.IsNullOrEmpty(sortingLayer))
        {
            layerId = playerSprite != null ? playerSprite.sortingLayerID : 0;
            order = (playerSprite != null ? playerSprite.sortingOrder : 0) + orderOffset;
            return;
        }

        int id = SortingLayer.NameToID(sortingLayer);
        if (SortingLayer.IsValid(id))
        {
            layerId = id;
        }
        else
        {
            layerId = 0;
            if (!warnedLayer)
            {
                warnedLayer = true;
                Debug.LogWarning("PlayerDamageEffects on '" + name + "': there is no sorting layer called \"" + sortingLayer + "\". Using Default.", this);
            }
        }
        order = orderOffset;
    }

    // Set every frame, not only on a change: TopDownJump also moves the player's child renderers between layers when the level changes.
    private void ApplySorting()
    {
        ApplySortingTo(smokePS);
        ApplySortingTo(sparkPS);
    }

    private void ApplySortingTo(ParticleSystem ps)
    {
        if (ps == null) return;

        int id, order;
        GetSorting(out id, out order);

        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        r.sortingLayerID = id;
        r.sortingOrder = order;
    }

    // ------------------------------------------------------------ building the particle systems

    // Applies every inspector value that is not per-frame. Runs once at the start and whenever something is edited.
    private void ApplyLook()
    {
        if (smokePS == null || sparkPS == null) return;

        ParticleSystem.MainModule main = smokePS.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(smokeLifetime.x, Mathf.Max(smokeLifetime.x, smokeLifetime.y));

        ParticleSystem.VelocityOverLifetimeModule vel = smokePS.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-smokeDrift * effectScale, smokeDrift * effectScale);
        vel.y = new ParticleSystem.MinMaxCurve(smokeRise * 0.7f * effectScale, smokeRise * 1.3f * effectScale);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        ParticleSystem.SizeOverLifetimeModule size = smokePS.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, smokeGrowth));

        ParticleSystem.ShapeModule smokeShape = smokePS.shape;
        smokeShape.radius = 0.08f * effectScale;

        ApplySparkLook(sparkPS, sparkSpeed, sparkLifetime, sparkSize);

        ApplySorting();
    }

    private void ApplySparkLook(ParticleSystem ps, Vector2 speed, Vector2 life, float sparkSizeValue)
    {
        ParticleSystem.MainModule main = ps.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x * effectScale, Mathf.Max(speed.x, speed.y) * effectScale);
        main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, Mathf.Max(life.x, life.y));
        main.startSize = new ParticleSystem.MinMaxCurve(sparkSizeValue * 0.6f * effectScale, sparkSizeValue * effectScale);
        main.startColor = new ParticleSystem.MinMaxGradient(sparkColorA, sparkColorB);

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.radius = 0.05f * effectScale;

        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        if (streakSparks)
        {
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 1f;
            r.velocityScale = streakLength;
            r.cameraVelocityScale = 0f;
        }
        else
        {
            r.renderMode = ParticleSystemRenderMode.Billboard;
        }
    }

    private ParticleSystem CreateSystem(string goName, Transform parent, bool spark, bool oneShot)
    {
        GameObject go = new GameObject(goName);
        go.layer = gameObject.layer;
        if (parent != null) go.transform.SetParent(parent, false);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // a new system starts playing with Unity's defaults; start from clean

        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = !oneShot;
        main.duration = oneShot ? 0.2f : 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0f;
        main.maxParticles = 300;
        main.startSpeed = 0f;
        if (oneShot) main.stopAction = ParticleSystemStopAction.Destroy;

        ParticleSystem.EmissionModule em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;   // flat in the XY plane, sparks fly outward
        shape.radiusThickness = 1f;

        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();

        if (spark)
        {
            // Bright, then cooling to orange, then gone
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.5f, 0.2f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });

            ParticleSystem.SizeOverLifetimeModule sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        }
        else
        {
            // Smoke fades in quickly and drifts away
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });

            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        }
        col.color = g;

        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = GetMaterial(spark);
        r.maxParticleSize = 1f;

        return ps;
    }

    // ------------------------------------------------------------ generated texture and material

    private static Material GetMaterial(bool spark)
    {
        if (spark)
        {
            if (sparkMat == null) sparkMat = MakeMaterial(GetTexture(true));
            return sparkMat;
        }

        if (smokeMat == null) smokeMat = MakeMaterial(GetTexture(false));
        return smokeMat;
    }

    private static Texture2D GetTexture(bool spark)
    {
        if (spark)
        {
            if (sparkTex == null) sparkTex = MakeTexture(32, true);
            return sparkTex;
        }

        if (smokeTex == null) smokeTex = MakeTexture(64, false);
        return smokeTex;
    }

    private static Material MakeMaterial(Texture2D tex)
    {
        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
        if (sh == null)
        {
            Debug.LogError("PlayerDamageEffects: could not find a shader for the particles.");
            return null;
        }

        Material m = new Material(sh);
        m.mainTexture = tex;
        m.hideFlags = HideFlags.HideAndDontSave;
        return m;
    }

    // White soft circle. Smoke: wide and fluffy. Spark: a small hot dot (stretched into a streak when Streak Sparks is on).
    private static Texture2D MakeTexture(int size, bool spark)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                float a = Mathf.Clamp01(1f - d);
                a = spark ? a * a : Mathf.SmoothStep(0f, 1f, a);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }

        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.Apply();
        return tex;
    }
}
