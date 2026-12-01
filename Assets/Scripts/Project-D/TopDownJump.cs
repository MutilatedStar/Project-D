using System;
using System.Collections.Generic;
using Ilumisoft.HealthSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cainos.PixelArtTopDown_Basic
{
    /// <summary>
    /// Which colliders a rule applies to. A collider matches when it is on a ticked PHYSICS layer, or when the sprite / tilemap on
    /// its object is on one of the listed SORTING layers (handy when walls and props share a physics layer but not a sorting layer).
    /// </summary>
    [Serializable]
    public class JumpColliderFilter
    {
        [Tooltip("Physics layers. A collider on any ticked layer matches.")]
        public LayerMask physicsLayers;

        [Tooltip("Sorting layer NAMES (Project Settings > Tags and Layers). A collider matches when the sprite or tilemap on its object is on one of them.")]
        public string[] sortingLayers = new string[0];

        private int[] sortingIds;   // resolved once in Prepare, so Matches never compares strings

        public bool IsEmpty
        {
            get { return physicsLayers.value == 0 && (sortingLayers == null || sortingLayers.Length == 0); }
        }

        public void Prepare(string owner, UnityEngine.Object context)
        {
            int count = sortingLayers != null ? sortingLayers.Length : 0;
            sortingIds = new int[count];
            for (int i = 0; i < count; i++)
            {
                if (TopDownJump.TryGetSortingLayerId(sortingLayers[i], out sortingIds[i])) continue;

                sortingIds[i] = int.MinValue;   // never equals a real id
                Debug.LogWarning("TopDownJump on '" + owner + "': there is no sorting layer called \"" + sortingLayers[i] + "\" " +
                                 "(Project Settings > Tags and Layers). That entry is ignored.", context);
            }
        }

        public bool Matches(Collider2D collider, Renderer renderer)
        {
            if ((physicsLayers.value & (1 << collider.gameObject.layer)) != 0) return true;
            if (renderer == null || sortingIds == null) return false;

            int id = renderer.sortingLayerID;
            for (int i = 0; i < sortingIds.Length; i++)
            {
                if (sortingIds[i] == id) return true;
            }
            return false;
        }
    }

    /// <summary>One step up: the physics layer and sorting layer the player is moved to.</summary>
    [Serializable]
    public struct JumpLevel
    {
        [Tooltip("Physics layer NAME the player moves to (the layer that collides with that level's walls). Empty = keep the one it has.")]
        public string physicsLayer;

        [Tooltip("Sorting layer NAME the player's sprites move to. Empty = keep the one they have.")]
        public string sortingLayer;
    }

    /// <summary>
    /// A "fake" jump for the top-down character. The body never leaves the ground (the Rigidbody2D keeps its position, so walls
    /// keep working like they always did); only the SPRITE rises along an arc while a shadow stays on the ground.
    ///
    ///   In the air   the player's hurt box is gone: CoopHealth.Airborne makes every hit do nothing (foes, lava, water and spikes
    ///                included), and any trigger colliders listed in "Hurtboxes" are switched off as well.
    ///   Jump OVER    while in the air, colliders that pass the "Jump Over" rule stop blocking the body, so the player can hop over
    ///                foes, crates and so on. "Never Jump Over" always wins: put the walls and the stage boundary there, or the
    ///                player could jump out of the stage. Anything that matches neither stays solid.
    ///   Jump ON      landing on a collider that passes the "Jump On" rule climbs one level: the player's physics layer and sorting
    ///                layer change to the next entry of "Levels". Walking off it (or jumping to lower ground) drops back down as a FALL (see below), but only
    ///                once the WHOLE body is clear of it: while any part of the body still overlaps it the player stays up, because
    ///                letting go earlier turns its collision back on inside the player and the physics shoves them off (a visible snap).
    ///                If the landing spot is inside something solid, or there is no higher level, the player keeps gliding at ground
    ///                height until the spot is free, and goes back to where the jump started after "Blocked Landing Seconds".
    ///   Draw order   while in the air the sprite is drawn above every sorting layer, except the ones listed in "Never Draw Over".
    ///                Among jumpers, the one that took off LATER is drawn on top (it is rising while the earlier one is coming down).
    ///   Fall         stepping off a raised level, by walking off its edge or by landing on lower ground after a jump, is a FALL (switch it off with
    ///                "Fall Enabled" for the old instant step down). The player drops level by level: its physics layer and sorting layer step
    ///                down with it, the shadow stays on the level it will land on and grows as the ground gets closer, the sprite itself drops
    ///                when "Height Per Level" is more than 0, and nothing can hurt the player while it is in the air. If the level below is
    ///                taken by something solid, the fall waits (up to "Blocked Landing Seconds") for it to clear. Landing can hurt ("Fall Damage").
    ///                FallTo(level) starts a fall from code (a trapdoor, a bridge that gives way).
    ///
    /// LEVELS FROM THE TILEMAPS   With "Use World Settings" ticked and the TopDownLevelWorld knowing the Tilemap of every level (Background / Middle / Top),
    ///                the player's level is read from the TILES under its body, not from colliders. So it knows which level it is on from the first frame,
    ///                a jump climbs exactly ONE level (onto the next level's tiles), and walking off the edge of the tiles of its level drops it, one level
    ///                at a time, onto the highest level that still has a tile under it. The colliders of a level's edge (the cliff) are only the walls that
    ///                stop you walking up: the jump passes the cliff of the NEXT level up by itself.
    ///
    /// TopDownCharacterController asks for the jump (TryJump) and reads IsInAir / SpeedMultiplier. This component does the rest.
    /// Needs CoopHealth.cs (the Airborne flag) and the player's solid (non-trigger) collider on this object or a child.
    ///
    /// SETUP: add it to the player prefab next to TopDownCharacterController. Nothing else is required: with the default settings the
    /// player hops, gets a shadow, cannot be hurt in the air, and cannot pass through anything. Then choose what it may jump over / onto.
    /// The Jump key must not also be a Move key (see the warning this script prints), or every step that way becomes a jump.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public class TopDownJump : MonoBehaviour, ILevelFaller
    {
        // ------------------------------------------------------------ inspector

        [Header("World (levels and fall numbers from the TopDownLevelWorld)")]
        [Tooltip("ON: the levels (their layers and Tilemaps) and the fall numbers come from the TopDownLevelWorld, so the player, the foes and the drop zones all agree. " +
                 "The Levels list and the Fall numbers below are then ignored. OFF: this script's own Levels list and collider rules are used, like before.")]
        [SerializeField] private bool useWorldSettings = true;

        [Header("The hop")]
        [Tooltip("How high the sprite rises at the top of the jump, in world units.")]
        [SerializeField, Min(0.05f)] private float jumpHeight = 0.7f;
        [Tooltip("Seconds from take-off to landing.")]
        [SerializeField, Min(0.1f)] private float jumpDuration = 0.55f;
        [Tooltip("Seconds after landing before the next jump is allowed.")]
        [SerializeField, Min(0f)] private float cooldown = 0.1f;
        [Tooltip("Walking speed in the air as a multiple of the ground speed (1 = the same). A little over 1 makes it feel like a leap.")]
        [SerializeField, Min(0.1f)] private float airSpeedMultiplier = 1.15f;

        [Header("Hurt box (gone while in the air)")]
        [Tooltip("OPTIONAL extra. TRIGGER colliders to switch off in the air (the hurt box a foe's hit box touches). The solid body must NOT be listed, " +
                 "or the player would fall through walls. CoopHealth.Airborne already stops all damage, so this can stay empty.")]
        [SerializeField] private Collider2D[] hurtboxes;

        [Header("Sprite and shadow")]
        [Tooltip("The SpriteRenderer the Animator drives. Empty = the one on this object.")]
        [SerializeField] private SpriteRenderer bodyRenderer;
        [Tooltip("OPTIONAL: the player's existing shadow object. It shrinks while the player is high. Empty = a simple pixel shadow is made and shown only while jumping.")]
        [SerializeField] private Transform shadow;
        [Tooltip("Made shadow only: where it sits at the player's feet, relative to the player.")]
        [SerializeField] private Vector2 shadowOffset = Vector2.zero;
        [Tooltip("Made shadow only: its size in world units.")]
        [SerializeField] private Vector2 shadowSize = new Vector2(0.8f, 0.4f);
        [Tooltip("Made shadow only: how dark it is.")]
        [SerializeField, Range(0f, 1f)] private float shadowOpacity = 0.35f;
        [Tooltip("How small the shadow gets at the top of the jump (1 = it does not change).")]
        [SerializeField, Range(0.2f, 1f)] private float shadowShrink = 0.6f;
        [Tooltip("OPTIONAL: other objects on the player that should rise with the sprite (a glow overlay, a held item). Only objects that sit still on the player: " +
                 "anything that moves itself every frame (a sword swing) would fight this.")]
        [SerializeField] private Transform[] liftedParts;

        [Header("Jump OVER: what the player can pass while in the air")]
        [Tooltip("Colliders the player flies over. Default is empty (nothing), so nothing can be jumped over until you choose. " +
                 "Everything works too, as long as Never Jump Over lists the walls.")]
        [SerializeField] private JumpColliderFilter jumpOver = new JumpColliderFilter();
        [Tooltip("EXCEPTIONS: always solid, even in the air. They beat Jump Over and Jump On. Put the walls and the stage boundary here.")]
        [SerializeField] private JumpColliderFilter neverJumpOver = new JumpColliderFilter();

        [Header("Jump ON: things to land on and go up a layer")]
        [Tooltip("Colliders the player can land on. Landing on one moves the player up one level. They count as jump-over things too, so they need not be listed above.")]
        [SerializeField] private JumpColliderFilter jumpOn = new JumpColliderFilter();
        [Tooltip("Element 0 = where the player lands after the FIRST step up, Element 1 = after the second... The level the player starts on is read from the player itself. " +
                 "Names must exist in Project Settings > Tags and Layers (physics layer and sorting layer are separate lists).")]
        [SerializeField] private JumpLevel[] levels =
        {
            new JumpLevel { physicsLayer = "Layer 2", sortingLayer = "Layer 2" },
            new JumpLevel { physicsLayer = "Layer 3", sortingLayer = "Layer 3" }
        };
        [Tooltip("How far the sprite is drawn higher for each level climbed (world units). 0 = the layer changes but the sprite stays level with the ground.")]
        [SerializeField, Min(0f)] private float heightPerLevel = 0f;

        [Header("Fall: dropping to a lower level")]
        [Tooltip("ON: stepping off a raised level (walking off its edge, or landing on lower ground after a jump) is a FALL: the player drops level by level, " +
                 "its physics and sorting layers follow it down and the shadow shows where it will land. OFF: the old instant step down. " +
                 "The sprite itself only visibly drops when Height Per Level above is more than 0; with 0 the layers, shadow, delay and damage still work.")]
        [SerializeField] private bool fallEnabled = true;
        [Tooltip("Seconds one level takes to fall from rest. A longer fall speeds up, so two levels take about 1.4 times as long as one.")]
        [SerializeField, Min(0.05f)] private float fallSecondsPerLevel = 0.2f;
        [Tooltip("ON: landing from a fall hurts. Damage = (levels fallen - Safe Fall Levels) x Damage Per Level, scaled by the difficulty like the other traps. " +
                 "OFF: falling never hurts.")]
        [SerializeField] private bool fallDamage = false;
        [Tooltip("Damage for every level fallen past the safe ones. 5 is the same as one tick of the electric tiles.")]
        [SerializeField, Min(0f)] private float fallDamagePerLevel = 5f;
        [Tooltip("This many levels can be fallen without damage. 0 = every level hurts.")]
        [SerializeField, Min(0)] private int safeFallLevels = 0;

        [Header("Draw order: what is drawn on top while in the air")]
        [Tooltip("While in the air the sprite is drawn above every sorting layer, so a jumping player is never hidden behind a wall, a prop or a foe. " +
                 "Of two jumpers, the one that took off LATER is drawn on top (it is rising while the other one is coming down).")]
        [SerializeField] private bool drawAboveWhileAirborne = true;
        [Tooltip("Sorting layer NAMES a jumping sprite is never drawn over (UI, a roof, a foreground overlay). It is drawn on the layer just below the " +
                 "lowest of these that sits above the player's own layer. Empty = above everything, UI layers included.")]
        [SerializeField] private string[] neverDrawOver = new string[0];

        [Header("Fine tuning")]
        [Tooltip("How far around the player colliders are checked for 'can I pass this?' while in the air.")]
        [SerializeField, Min(0.5f)] private float scanRadius = 1.25f;
        [Tooltip("A landing that is blocked (inside something solid) keeps the player gliding at ground height this long, then sends them back to where the jump started.")]
        [SerializeField, Min(0.1f)] private float blockedLandingSeconds = 1f;

        [Header("Debug")]
        [Tooltip("Prints, once at the start, the Jump keys this player really answers to and where they come from. Switch it off once the keys are right. " +
                 "Also in Play mode: the three dots of this component > Log Jump Keys.")]
        [SerializeField] private bool logKeysAtStart = true;

        // ------------------------------------------------------------ what other scripts can use

        /// <summary>True from take-off until the landing is complete (also while a blocked landing is being waited out).</summary>
        public bool IsAirborne { get { return airborne; } }

        /// <summary>Multiply the walking speed by this: the air speed while jumping, 1 on the ground.</summary>
        public float SpeedMultiplier { get { return airborne ? airSpeedMultiplier : 1f; } }

        /// <summary>0 on the ground, 1 on the first raised level, 2 on the second... (the level whose layers the player is on right now).</summary>
        public int Level { get { return appliedLevel; } }

        /// <summary>How high the sprite is drawn above the ground right now (arc plus the height of the level).</summary>
        public float Height { get { return visualBase + arc; } }

        /// <summary>Raised at take-off.</summary>
        public event Action Jumped;

        /// <summary>Raised when the player is down again (a blocked landing that sent them back to the take-off spot raises it too).</summary>
        public event Action Landed;

        /// <summary>Raised when the level changes (up or down), with the new level. A fall raises it once for every level it passes.</summary>
        public event Action<int> LevelChanged;

        /// <summary>True from the moment a fall begins until the player has landed.</summary>
        public bool IsFalling { get { return falling; } }

        /// <summary>True while jumping OR falling: no walk cycle, no footsteps, no hurt box. The controller reads this.</summary>
        public bool IsInAir { get { return airborne || falling; } }

        /// <summary>Raised when a fall begins, with how many levels it covers at least (a fall can grow if the player steers off a lower step too).</summary>
        public event Action<int> FallStarted;

        /// <summary>Raised when the player lands from a fall, with how many levels they fell. Handy for a thud sound or dust.</summary>
        public event Action<int> Fell;

        /// <summary>Starts a jump if one can start now. Returns true when it did.</summary>
        public bool TryJump()
        {
            if (airborne || falling || cooldownLeft > 0f || !isActiveAndEnabled) return false;
            if (health != null && !health.IsAlive) return false;

            BeginJump();
            return true;
        }

        /// <summary>
        /// Drops the player down to <paramref name="level"/> (0 = the ground) as a fall, from code: a trapdoor, a bridge that gives way.
        /// Returns false when there is nothing to fall to (already at or below that level) or the player is already in the air.
        /// The collider the player stood on is let go as soon as the fall starts, so switch it off first (or call this when the player is
        /// no longer over it). With "Fall Enabled" off the step down is instant, like before.
        /// </summary>
        public bool FallTo(int level)
        {
            if (airborne || falling || !isActiveAndEnabled) return false;

            if (tileMode)
            {
                level = Mathf.Clamp(level, 0, appliedLevel);
                if (level >= appliedLevel) return false;

                if (fallEnabled) BeginTileFall(level, true, false);
                else ApplyLevel(level);
                return true;
            }

            level = Mathf.Clamp(level, 0, supports.Count);
            if (level >= supports.Count) return false;

            if (fallEnabled) BeginFall(level);
            else ReleaseSupportsTo(level, true);
            return true;
        }

        // ------------------------------------------------------------ state

        private enum Rule { Solid, Over, Climb }

        private const float LiftEpsilon = 0.001f;   // below this the sprite counts as "on the ground"
        private const float LevelLiftSpeed = 6f;    // world units per second the sprite rises or sinks when the level changes
        private const int RuleCacheLimit = 256;     // the rule cache is emptied when it grows past this

        private Rigidbody2D rb;
        private CoopHealth health;
        private Collider2D[] solids;                                       // the player's non-trigger colliders (the body)
        private readonly List<Collider2D> triggerHurtboxes = new List<Collider2D>();

        private bool airborne;
        private float elapsed;
        private float arc;                  // height from the jump itself
        private float visualBase;           // height from the level (heightPerLevel), eased
        private float cooldownLeft;
        private float blockedFor;
        private Vector2 takeoffPosition;

        // The fall. fallDepth counts the levels dropped so far (fractional); the body's layers follow it down one level at a time.
        private bool falling;
        private bool fallAfterLanding;      // a jump landed lower than it took off: the fall starts the moment the jump has ended
        private int fallFromLevel;          // the level the fall started from
        private float fallDepth;
        private float fallSpeed;            // levels per second
        private float fallHigh;             // 0..1: how far above the landing spot the player still is (the shadow's size follows it)
        private float fallShadowLift;       // where the shadow sits while falling: on the level the player will land on
        private readonly List<Collider2D> fallOverlaps = new List<Collider2D>(16);

        // The world. tileMode = the levels are read from the Tilemaps (see SetUpWorld).
        private TopDownLevelWorld world;
        private TopDownLevelToggle toggle;
        private bool tileMode;
        private bool fallWhenUnsupported = true;
        private float unsupportedDelay = 0.05f;
        private float unsupportedFor;
        private float resyncUntil;          // until then the level is simply read from the tiles under the feet (scene start, a door, a teleport)
        private int pendingLanding;         // tile mode: the level a jump came down on when that is lower than where it began (the fall that follows ends there)
        private int fallForcedLevel = -1;   // tile mode, >= 0: FallTo(level) lands on exactly this level whatever is below
        private const float ResyncSeconds = 0.3f;

        // Drawing order. sortAboveAll: the player keeps its own (top) sorting layer on every level. During a fall it takes the layers of the levels it passes.
        private bool sortAboveAll;
        private bool fallFollowsLevels;
        private int topSorting;

        [Header("Debug")]
        [Tooltip("Writes a Console line every time the level, or what is under the player, changes. Switch it off when everything works.")]
        [SerializeField] private bool logLevels = true;
        private int loggedCentre = -9, loggedBody = -9, loggedLevel = -9;
        // What a fall costs (read at the end of every fall when Log Levels is on): the slowest frame of the whole game, and the slowest this script's own work took.
        private int probeFrames;
        private float probeStartedAt;
        private double probeSlowestFrame, probeSlide, probeLevelStep, probeColliders;
        private static double NowMs() { return System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }

        private Vector2 lastGroundPosition;     // where the body last was with nothing higher under it (the cliff puts it back there)
        private bool hasLastGroundPosition;
        private float cliffLogAt = -10f;
        private const float TeleportDistance = 1.5f;   // a move this long in ONE frame is a door or a spawn, not a walk

        // The visible drop of a fall (tile mode).
        private float fallDropDistance = 0.5f;
        private bool fallDrops;                 // this fall slides the player down the screen (a walk off an edge)
        private float fallDropDone;
        private readonly RaycastHit2D[] dropHits = new RaycastHit2D[8];
        private Collider2D lastBlocker;
        private bool blockedLogged;

        // Tile mode: which levels' edges the body touches. Re-applied when the level or the air/ground state changes (and now and then).
        private int colliderLevelApplied = -2;
        private bool colliderAirApplied;
        private float colliderRefreshIn;

        // Colliders that stopped blocking us for this jump, and colliders we are standing on (one per level climbed).
        private readonly HashSet<Collider2D> ignored = new HashSet<Collider2D>();
        private readonly List<Collider2D> supports = new List<Collider2D>();
        private readonly Dictionary<Collider2D, Rule> rules = new Dictionary<Collider2D, Rule>(32);
        private readonly List<Collider2D> scanResults = new List<Collider2D>(32);
        private readonly Collider2D[] pointResults = new Collider2D[16];
        private ContactFilter2D scanFilter;     // solid colliders only: a trigger never blocks the body
        private ContactFilter2D pointFilter;    // triggers too: a trigger can be the thing you land on

        // Levels: index 0 = the layers the player starts on.
        private int[] physicsByLevel;
        private int[] sortingByLevel;
        private int currentPhysics;
        private int currentSorting;
        private int appliedLevel;

        // Draw order in the air. airSortingByLevel[level] = the sorting layer the sprite is drawn on while jumping from that level.
        private int[] airSortingByLevel;
        private int[] neverDrawOverIds;
        private const int AirOrderBase = 10000;     // order in layer of the lowest jumper: above anything a layer normally holds
        private const int AirOrderStride = 100;     // room between two jumpers for the parts that ride with each (see SortParts)

        // Everyone who is in the air right now, in take-off order. The later in the list, the higher it is drawn.
        private static readonly List<TopDownJump> airborneOrder = new List<TopDownJump>();

        // Renderers of the lifted parts that were moved to the air layer, with the order they had. Put back on landing.
        private readonly List<Renderer> airParts = new List<Renderer>();
        private readonly List<int> airPartOrders = new List<int>();
        private bool partsInAir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            airborneOrder.Clear();   // survives between Play sessions when domain reload is switched off
        }

        // The order in layer of this jumper's sprite: one step above everyone who took off before it.
        private int AirOrder
        {
            get { return AirOrderBase + Mathf.Max(0, airborneOrder.IndexOf(this)) * AirOrderStride; }
        }

        // The sprite copy that is drawn raised (the Animator-driven sprite itself cannot move without moving the body).
        private SpriteRenderer body;
        private SpriteRenderer proxy;
        private SortingGroup proxyGroup;
        private bool proxyShown;

        private SpriteRenderer shadowRenderer;
        private bool shadowIsMade;
        private Vector3 shadowBaseScale;
        private Vector3 shadowBaseLocal;

        private Vector3[] partBase;
        private bool partsLifted;

        private static Sprite madeShadowSprite;
        private const int ShadowTextureWidth = 16;
        private const int ShadowTextureHeight = 8;
        private const float ShadowPixelsPerUnit = 16f;

        /// <summary>The soft pixel ellipse every jump shadow shares (made the first time it is asked for).</summary>
        public static Sprite SharedShadowSprite
        {
            get
            {
                if (madeShadowSprite == null) madeShadowSprite = CreateShadowSprite();
                return madeShadowSprite;
            }
        }

        /// <summary>That sprite's size in world units at scale 1 (width, height).</summary>
        public static Vector2 SharedShadowNaturalSize
        {
            get { return new Vector2(ShadowTextureWidth / ShadowPixelsPerUnit, ShadowTextureHeight / ShadowPixelsPerUnit); }
        }

        // ------------------------------------------------------------ setup

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            health = GetComponent<CoopHealth>();
            if (health == null)
            {
                Debug.LogWarning("TopDownJump on '" + name + "': there is no CoopHealth on this object, so the player is NOT protected while in the air " +
                                 "(only the colliders in Hurtboxes are switched off).", this);
            }

            SetUpWorld();
            CacheColliders();
            BuildSpriteProxy();
            BuildShadow();
            ResolveNeverDrawOver();
            BuildLevels();

            jumpOver.Prepare(name, this);
            neverJumpOver.Prepare(name, this);
            jumpOn.Prepare(name, this);

            scanFilter = new ContactFilter2D();
            scanFilter.useTriggers = false;
            pointFilter = new ContactFilter2D();
            pointFilter.useTriggers = true;

            if (jumpOver.physicsLayers.value == -1 && neverJumpOver.IsEmpty)
            {
                Debug.LogWarning("TopDownJump on '" + name + "': Jump Over is set to Everything and Never Jump Over is empty, so the player can jump over " +
                                 "walls and leave the stage. Put the walls' layer (or sorting layer) in Never Jump Over.", this);
            }
        }

        // This script never reads the Jump key itself (the controller asks PlayerInputSource.JumpPressed), so whatever keys
        // PlayerInputSource holds for this player are the keys that jump. Start only reports them, so a wrong setup is visible.
        private void Start()
        {
            PlayerInputSource input = PlayerInputSource.For(gameObject);
            if (input == null) return;

            if (logKeysAtStart) LogJumpKeys(input);
            WarnIfJumpKeyIsShared(input);
        }

        [ContextMenu("Log Jump Keys")]
        private void LogJumpKeysNow()
        {
            if (!Application.isPlaying) return;   // PlayerInputSource.For would attach components in edit mode

            PlayerInputSource input = PlayerInputSource.For(gameObject);
            if (input != null) LogJumpKeys(input);
        }

        private void OnEnable()
        {
            FloorController.FloorChanged += HandleFloorChanged;
            TopDownLevelWorld.Register(this);
            resyncUntil = Time.time + ResyncSeconds;
        }

        private void OnDisable()
        {
            FloorController.FloorChanged -= HandleFloorChanged;
            TopDownLevelWorld.Unregister(this);
            ResetToGround();
        }

        // A door or the Shop moved the player: whatever they were jumping over or standing on is somewhere else now.
        private void HandleFloorChanged(int floor)
        {
            ResetToGround();
        }

        private void CacheColliders()
        {
            Collider2D[] all = GetComponentsInChildren<Collider2D>();
            List<Collider2D> solid = new List<Collider2D>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i].isTrigger) solid.Add(all[i]);
            }
            solids = solid.ToArray();

            if (hurtboxes == null) return;
            for (int i = 0; i < hurtboxes.Length; i++)
            {
                Collider2D c = hurtboxes[i];
                if (c == null) continue;

                if (!c.isTrigger)
                {
                    Debug.LogWarning("TopDownJump on '" + name + "': '" + c.name + "' in Hurtboxes is not a trigger, so it is the solid body and " +
                                     "switching it off would drop the player through walls. It is ignored.", c);
                    continue;
                }
                triggerHurtboxes.Add(c);
            }
        }

        // The Animator draws the player's sprite on the player's own object, which cannot move without taking the body with it.
        // So while the player is high, that renderer is hidden and a copy is drawn raised instead. The copy sits in its own
        // Sorting Group. On the ground the group is sorted like the player (by ground position). In the air it is moved to the top
        // sorting layer (see "Never Draw Over") at an order given by take-off time, so a jumper is never hidden behind what it flies over.
        private void BuildSpriteProxy()
        {
            body = bodyRenderer != null ? bodyRenderer : GetComponent<SpriteRenderer>();
            if (body == null)
            {
                Debug.LogWarning("TopDownJump on '" + name + "': no SpriteRenderer found (set Body Renderer). The sprite will not rise; " +
                                 "the shadow, the hurt box and the layers still work.", this);
                return;
            }

            GameObject group = new GameObject("JumpVisual");
            group.layer = gameObject.layer;
            group.transform.SetParent(body.transform, false);
            proxyGroup = group.AddComponent<SortingGroup>();

            GameObject sprite = new GameObject("JumpSprite");
            sprite.layer = gameObject.layer;
            sprite.transform.SetParent(group.transform, false);
            proxy = sprite.AddComponent<SpriteRenderer>();

            group.SetActive(false);
        }

        private void BuildShadow()
        {
            if (shadow != null)
            {
                shadowRenderer = shadow.GetComponent<SpriteRenderer>();
                shadowBaseScale = shadow.localScale;
                shadowBaseLocal = shadow.localPosition;
                return;
            }

            if (madeShadowSprite == null) madeShadowSprite = CreateShadowSprite();

            GameObject go = new GameObject("JumpShadow");
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            shadow = go.transform;
            shadowIsMade = true;

            shadowRenderer = go.AddComponent<SpriteRenderer>();
            shadowRenderer.sprite = madeShadowSprite;
            shadowRenderer.color = new Color(0f, 0f, 0f, shadowOpacity);
            shadowRenderer.sortingLayerID = body != null ? body.sortingLayerID : 0;
            shadowRenderer.sortingOrder = body != null ? body.sortingOrder - 1 : -1;
            shadowRenderer.enabled = false;

            float naturalWidth = ShadowTextureWidth / ShadowPixelsPerUnit;
            float naturalHeight = ShadowTextureHeight / ShadowPixelsPerUnit;
            shadowBaseScale = new Vector3(shadowSize.x / naturalWidth, shadowSize.y / naturalHeight, 1f);
            shadowBaseLocal = new Vector3(shadowOffset.x, shadowOffset.y, 0f);
            shadow.localScale = shadowBaseScale;
            shadow.localPosition = shadowBaseLocal;
        }

        // A small hard-edged ellipse, so it matches pixel art. Made once and shared by every player.
        private static Sprite CreateShadowSprite()
        {
            Texture2D texture = new Texture2D(ShadowTextureWidth, ShadowTextureHeight, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.HideAndDontSave;

            Color32[] pixels = new Color32[ShadowTextureWidth * ShadowTextureHeight];
            for (int y = 0; y < ShadowTextureHeight; y++)
            {
                for (int x = 0; x < ShadowTextureWidth; x++)
                {
                    float nx = (x + 0.5f - ShadowTextureWidth * 0.5f) / (ShadowTextureWidth * 0.5f);
                    float ny = (y + 0.5f - ShadowTextureHeight * 0.5f) / (ShadowTextureHeight * 0.5f);
                    bool inside = nx * nx + ny * ny <= 1f;
                    pixels[y * ShadowTextureWidth + x] = new Color32(0, 0, 0, (byte)(inside ? 255 : 0));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();

            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, ShadowTextureWidth, ShadowTextureHeight), new Vector2(0.5f, 0.5f), ShadowPixelsPerUnit);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        // Level 0 = the layers the player starts on. Each entry of Levels adds one step up; a blank or unknown name keeps the one below.
        private void BuildLevels()
        {
            if (world != null)
            {
                BuildWorldLevels();
                return;
            }

            int count = levels != null ? levels.Length : 0;
            physicsByLevel = new int[count + 1];
            sortingByLevel = new int[count + 1];
            physicsByLevel[0] = gameObject.layer;
            sortingByLevel[0] = body != null ? body.sortingLayerID : 0;

            for (int i = 0; i < count; i++)
            {
                physicsByLevel[i + 1] = ResolvePhysicsLayer(levels[i].physicsLayer, physicsByLevel[i]);
                sortingByLevel[i + 1] = ResolveSortingLayer(levels[i].sortingLayer, sortingByLevel[i]);
            }

            airSortingByLevel = new int[count + 1];
            for (int i = 0; i <= count; i++) airSortingByLevel[i] = ResolveAirSorting(sortingByLevel[i]);

            currentPhysics = physicsByLevel[0];
            currentSorting = sortingByLevel[0];
            appliedLevel = 0;
        }

        private int ResolvePhysicsLayer(string layerName, int fallback)
        {
            if (string.IsNullOrEmpty(layerName)) return fallback;

            int layer = LayerMask.NameToLayer(layerName);
            if (layer >= 0) return layer;

            if (!jumpOn.IsEmpty)
            {
                Debug.LogWarning("TopDownJump on '" + name + "': Levels names a physics layer \"" + layerName + "\" that does not exist " +
                                 "(Project Settings > Tags and Layers), so that step keeps the layer below it.", this);
            }
            return fallback;
        }

        private int ResolveSortingLayer(string layerName, int fallback)
        {
            if (string.IsNullOrEmpty(layerName)) return fallback;

            int id;
            if (TryGetSortingLayerId(layerName, out id)) return id;

            if (!jumpOn.IsEmpty)
            {
                Debug.LogWarning("TopDownJump on '" + name + "': Levels names a sorting layer \"" + layerName + "\" that does not exist " +
                                 "(Project Settings > Tags and Layers), so that step keeps the sorting layer below it.", this);
            }
            return fallback;
        }

        // The sorting layers a jumping sprite is never drawn over, as ids.
        private void ResolveNeverDrawOver()
        {
            int count = neverDrawOver != null ? neverDrawOver.Length : 0;
            neverDrawOverIds = new int[count];
            for (int i = 0; i < count; i++)
            {
                if (TryGetSortingLayerId(neverDrawOver[i], out neverDrawOverIds[i])) continue;

                neverDrawOverIds[i] = int.MinValue;   // never equals a real id
                Debug.LogWarning("TopDownJump on '" + name + "': Never Draw Over names a sorting layer \"" + neverDrawOver[i] + "\" that does not exist " +
                                 "(Project Settings > Tags and Layers). That entry is ignored.", this);
            }
        }

        // Where a sprite that normally sits on this sorting layer is drawn while it is in the air: the highest layer there is, or the one
        // just below the lowest "Never Draw Over" layer above it. Layers below its own never matter, they are under it already.
        private int ResolveAirSorting(int ownLayerId)
        {
            if (IsNeverDrawOver(ownLayerId)) return ownLayerId;

            SortingLayer[] layers = SortingLayer.layers;
            Array.Sort(layers, (a, b) => a.value.CompareTo(b.value));   // bottom to top

            int own = -1;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].id != ownLayerId) continue;
                own = i;
                break;
            }
            if (own < 0) return ownLayerId;

            int top = layers.Length - 1;
            for (int i = own + 1; i < layers.Length; i++)
            {
                if (!IsNeverDrawOver(layers[i].id)) continue;
                top = i - 1;   // always >= own
                break;
            }
            return layers[top].id;
        }

        private bool IsNeverDrawOver(int layerId)
        {
            for (int i = 0; i < neverDrawOverIds.Length; i++)
            {
                if (neverDrawOverIds[i] == layerId) return true;
            }
            return false;
        }

        /// <summary>Finds a sorting layer by name. SortingLayer.NameToID answers 0 (Default) for a typo, so the list is searched instead.</summary>
        public static bool TryGetSortingLayerId(string layerName, out int id)
        {
            SortingLayer[] all = SortingLayer.layers;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == layerName)
                {
                    id = all[i].id;
                    return true;
                }
            }
            id = 0;
            return false;
        }

        // What this player's PlayerInputSource really holds for Jump, and who owns it. With a PlayerInputHub in the scene the hub owns every
        // player's keys and copies them over the character's own PlayerInputSource when the character wakes up, so keys typed on the character
        // are lost. Keys changed in Play mode are not kept when Play mode stops, so edit them with Play mode off.
        // The line splits the answer into this player's own list and the Solo Extra Keys, because a key that is left in EITHER one still jumps:
        // a Jump list is an array (Player 1's default is Space AND W), and changing one element leaves the others in place.
        private void LogJumpKeys(PlayerInputSource input)
        {
            string owner = input.Hub != null
                ? "the PlayerInputHub in the scene (change them in that player's slot there; keys typed on the character's own PlayerInputSource are overwritten)"
                : "this character's own PlayerInputSource (there is no PlayerInputHub in the scene)";

            KeyCode[] own = null;
            if (input.keysByPlayer != null)
            {
                int index = Mathf.Clamp(input.playerNumber, 1, PlayerInputSource.MaxPlayers) - 1;
                if (index < input.keysByPlayer.Length && input.keysByPlayer[index] != null) own = input.keysByPlayer[index].Get(PlayerAction.Jump);
            }
            KeyCode[] solo = input.soloExtraKeys != null ? input.soloExtraKeys.Get(PlayerAction.Jump) : null;

            Debug.Log("TopDownJump on '" + name + "' (Player " + input.playerNumber + "): Jump keys in use = [" + JoinKeys(input.KeysFor(PlayerAction.Jump)) + "]. " +
                      "This player's own Jump list = [" + JoinKeys(own) + "]. " +
                      "Solo Extra Keys Jump (Player 1 only, while Player 2 is out of the game) = [" + JoinKeys(solo) + "]. " +
                      "Controller button = " + input.PadButtonFor(PlayerAction.Jump) + ", keyboard on = " + input.KeyboardEnabled + ", " +
                      "two players = " + PlayerInputSource.TwoPlayers + ". Keys come from " + owner + ".", this);
        }

        private static string JoinKeys(KeyCode[] keys)
        {
            return keys == null || keys.Length == 0 ? "none" : string.Join(", ", keys);
        }

        // Jump has its own key in a top-down game, but the defaults share it with Move (Player 1: W, Player 2: Up Arrow, made for the Platformer
        // controller) and a key can be listed for two actions at once (Player 2's Swap is "/" by default). PlayerInputSource only warns about
        // keys shared between two PLAYERS, so the clash inside one player is checked here.
        private void WarnIfJumpKeyIsShared(PlayerInputSource input)
        {
            KeyCode[] jumpKeys = input.KeysFor(PlayerAction.Jump);
            for (int a = 0; a < PlayerInputSource.ActionCount; a++)
            {
                PlayerAction action = (PlayerAction)a;
                if (action == PlayerAction.Jump) continue;

                KeyCode[] otherKeys = input.KeysFor(action);
                for (int j = 0; j < jumpKeys.Length; j++)
                {
                    if (Array.IndexOf(otherKeys, jumpKeys[j]) < 0) continue;

                    Debug.LogWarning("TopDownJump on '" + name + "' (Player " + input.playerNumber + "): the Jump key " + jumpKeys[j] + " is also a " +
                                     action + " key, so one press does both. Give Jump a key of its own in the PlayerInputHub " +
                                     "(and check the \"Solo Extra Keys\" there too).", this);
                    return;   // one warning is enough
                }
            }
        }

        // ------------------------------------------------------------ the jump

        private void Update()
        {
            float dt = Time.deltaTime;
            if (cooldownLeft > 0f) cooldownLeft -= dt;

            if (airborne) FlyStep(dt);
            else if (falling) FallStep(dt);
            else if (tileMode) TileGroundStep(dt);
            else if (supports.Count > 0) StepDownIfUnsupported();

            // While falling, FallStep sets the lift itself.
            if (!falling) visualBase = Mathf.MoveTowards(visualBase, (tileMode ? appliedLevel : supports.Count) * heightPerLevel, LevelLiftSpeed * dt);

            if (tileMode && (airborne || falling))
            {
                lastGroundPosition = rb.position;
                hasLastGroundPosition = true;
            }

            RefreshLevelColliders(dt, false);
        }

        // The body only touches the edge of its own level and the level above it (see TopDownLevelWorld.ShouldCollide). In the air it touches none.
        private void RefreshLevelColliders(float dt, bool force)
        {
            if (!tileMode) return;

            bool inAir = airborne || falling;
            colliderRefreshIn -= dt;
            if (!force && appliedLevel == colliderLevelApplied && inAir == colliderAirApplied && colliderRefreshIn > 0f) return;

            colliderLevelApplied = appliedLevel;
            colliderAirApplied = inAir;
            colliderRefreshIn = 1f;   // a collider that was switched off and on again forgets what it ignores
            double collidersStart = NowMs();
            world.ApplyLevelColliders(solids, appliedLevel, inAir);
            probeColliders = System.Math.Max(probeColliders, NowMs() - collidersStart);
        }

        private void BeginJump()
        {
            airborne = true;
            elapsed = 0f;
            blockedFor = 0f;
            arc = 0f;
            takeoffPosition = rb.position;
            RefreshLevelColliders(0f, true);   // the edges stop blocking before the first physics step of the jump

            if (!airborneOrder.Contains(this)) airborneOrder.Add(this);   // drawn above everyone who took off before

            SetHittable(false);
            IgnoreNearbyPassables();   // before the first physics step, so nothing next to the player can stop the take-off

            if (Jumped != null) Jumped();
        }

        private void FlyStep(float dt)
        {
            elapsed += dt;
            float t = Mathf.Clamp01(elapsed / jumpDuration);
            arc = jumpHeight * 4f * t * (1f - t);   // a parabola: 0 at take-off, jumpHeight halfway, 0 at the landing

            IgnoreNearbyPassables();
            if (t < 1f) return;

            // The arc is over. Land if the spot is free; otherwise glide at ground height until it is.
            arc = 0f;
            if (TryLand())
            {
                EndJump();

                // Landed on lower ground than the jump started from: the rest of the way down is a fall.
                if (fallAfterLanding)
                {
                    fallAfterLanding = false;
                    StartFall();
                }
                return;
            }

            blockedFor += dt;
            if (blockedFor >= blockedLandingSeconds) ReturnToTakeoff();
        }

        private void EndJump()
        {
            airborne = false;
            arc = 0f;
            elapsed = 0f;
            blockedFor = 0f;
            cooldownLeft = cooldown;

            airborneOrder.Remove(this);
            RestoreCollisions();
            SetHittable(true);

            if (Landed != null) Landed();
        }

        // A landing that stayed blocked: back to where the jump started, which was a legal spot.
        private void ReturnToTakeoff()
        {
            rb.position = takeoffPosition;
            rb.linearVelocity = Vector2.zero;
            EndJump();
        }

        // Cancels everything: used when the component is switched off and when the floor changes.
        private void ResetToGround()
        {
            airborne = false;
            falling = false;
            fallAfterLanding = false;
            fallDepth = 0f;
            fallSpeed = 0f;
            fallHigh = 0f;
            arc = 0f;
            elapsed = 0f;
            blockedFor = 0f;
            visualBase = 0f;

            airborneOrder.Remove(this);
            RestoreCollisions();
            ReleaseSupportsTo(0, true);
            SetHittable(true);
            unsupportedFor = 0f;
            fallForcedLevel = -1;
            resyncUntil = Time.time + ResyncSeconds;   // tile mode: the level is read from the tiles again once the player is where it is going to be

            if (proxyShown) SetLifted(false);
            SortParts(false);   // after ReleaseSupportsTo: parts go back to the layer the player ends up on
            LiftParts(0f);
            if (shadowIsMade && shadowRenderer != null) shadowRenderer.enabled = false;
        }

        private void SetHittable(bool hittable)
        {
            if (health != null) health.Airborne = !hittable;

            for (int i = 0; i < triggerHurtboxes.Count; i++)
            {
                if (triggerHurtboxes[i] != null) triggerHurtboxes[i].enabled = hittable;
            }
        }

        // ------------------------------------------------------------ jump over

        // Where the body is: the middle of the solid collider, the same spot FloorManager reads hazard tiles at.
        private Vector2 FeetPoint
        {
            get
            {
                if (solids.Length > 0 && solids[0] != null) return solids[0].bounds.center;
                return rb.position;
            }
        }

        // Every frame in the air: colliders near the player that may be passed stop blocking the body. Colliders that walk into
        // range later (a foe) are caught on the next frame. Solid ones stay solid.
        private void IgnoreNearbyPassables()
        {
            Physics2D.OverlapCircle(FeetPoint, scanRadius, scanFilter, scanResults);

            for (int i = 0; i < scanResults.Count; i++)
            {
                Collider2D c = scanResults[i];
                if (c == null || ignored.Contains(c) || c.transform.IsChildOf(transform)) continue;
                if (IndexInSupports(c, supports.Count) >= 0) continue;   // already passed: we stand on it
                if (RuleFor(c) == Rule.Solid && !CliffAbove(c)) continue;

                SetPairIgnored(c, true);
                ignored.Add(c);
            }
        }

        // The rule for one collider, worked out once and remembered. Never Jump Over wins, then Jump On, then Jump Over.
        private Rule RuleFor(Collider2D c)
        {
            Rule rule;
            if (rules.TryGetValue(c, out rule)) return rule;

            Renderer r = c.GetComponent<Renderer>();
            if (r == null) r = c.GetComponentInParent<Renderer>();

            if (neverJumpOver.Matches(c, r)) rule = Rule.Solid;
            else if (jumpOn.Matches(c, r)) rule = Rule.Climb;
            else if (jumpOver.Matches(c, r)) rule = Rule.Over;
            else rule = Rule.Solid;

            if (rules.Count > RuleCacheLimit) rules.Clear();
            rules[c] = rule;
            return rule;
        }

        private void SetPairIgnored(Collider2D other, bool ignore)
        {
            if (!ignore && tileMode)
            {
                int edgeLevel = world.LevelOfTilemap(other);
                if (edgeLevel >= 0 && !world.ShouldCollide(appliedLevel, edgeLevel, airborne || falling)) ignore = true;
            }

            for (int s = 0; s < solids.Length; s++)
            {
                if (solids[s] != null) Physics2D.IgnoreCollision(solids[s], other, ignore);
            }
        }

        // Everything that was passed through this jump blocks again. Supports (what we stand on) are not in the set, so they stay passable.
        private void RestoreCollisions()
        {
            foreach (Collider2D c in ignored)
            {
                if (c != null) SetPairIgnored(c, false);
            }
            ignored.Clear();
        }

        // ------------------------------------------------------------ landing and levels

        // True when the player can come down here (and does: supports and layers are updated). False = blocked, try again next frame.
        private bool TryLand()
        {
            Vector2 feet = FeetPoint;
            int keep;
            Collider2D climbOnto = null;
            int destination;

            if (tileMode)
            {
                // The tiles say where we came down: onto the next level up (one level at most), staying, or lower.
                keep = 0;
                destination = TileLandingLevel(feet);
                if (destination < 0) return false;   // the tiles under us are two or more levels up: too high to land on
            }
            else
            {
                // Supports still under the feet, from the top down (a support we jumped away from is let go).
                keep = supports.Count;
                while (keep > 0 && !IsUnder(supports[keep - 1], feet)) keep--;

                // A jump-on collider under the feet that we were not standing on yet: climb onto it.
                climbOnto = FindNewSupport(feet, keep);

                // Nothing new to climb onto: a support we only just left with the middle of the body, but still overlap, keeps us up.
                // (Letting go would turn its collision back on inside the player and shove them off. With something new to climb onto the
                // centre rule above stays, so hopping between two neighbouring jump-on things does not stack a level.)
                if (climbOnto == null)
                {
                    while (keep < supports.Count && StillOn(supports[keep], feet)) keep++;
                }

                destination = keep + (climbOnto != null ? 1 : 0);
            }
            if (destination >= physicsByLevel.Length) return false;   // nothing higher to stand on

            // Anything else we flew over and still overlap would shove the player out when it becomes solid again.
            // With a fall coming, the player stays on the layer it jumped from for a moment, so that layer counts too.
            int destinationLayer = physicsByLevel[destination];
            foreach (Collider2D c in ignored)
            {
                if (c == null || c == climbOnto) continue;
                if (tileMode && world.LevelOfTilemap(c) >= 0) continue;   // the edges of the levels are judged below, by level, not by layer
                int otherLayer = c.gameObject.layer;
                bool collidesThere = !Physics2D.GetIgnoreLayerCollision(destinationLayer, otherLayer);
                bool collidesNow = fallEnabled && !Physics2D.GetIgnoreLayerCollision(currentPhysics, otherLayer);
                if (!collidesThere && !collidesNow) continue;   // would not collide anyway
                if (OverlapsBody(c)) return false;
            }

            // Tile mode: the edges of the level we land on (and the one above it) would shove us if they overlapped us when they switch back on.
            if (tileMode)
            {
                for (int level = 0; level < physicsByLevel.Length; level++)
                {
                    bool touchesThere = world.ShouldCollide(destination, level, false);
                    bool touchesNow = fallEnabled && world.ShouldCollide(appliedLevel, level, false);
                    if (!touchesThere && !touchesNow) continue;

                    Collider2D[] edges = world.CollidersOfLevel(level);
                    for (int e = 0; e < edges.Length; e++)
                    {
                        if (edges[e] != null && OverlapsBody(edges[e])) return false;
                    }
                }
            }

            ReleaseSupportsTo(keep, false);
            if (climbOnto != null)
            {
                ignored.Remove(climbOnto);   // from now on it is a support: it stays passable until we leave it
                supports.Add(climbOnto);
            }

            // Landing LOWER than the level the jump started from: the way down is a fall (StartFall runs when the jump has ended).
            int standing = tileMode ? destination : supports.Count;
            // In tile mode a jump down simply lands on the lower level: the jump's own arc was the fall (a second fall after it made the player stutter in the air).
            if (fallEnabled && !tileMode && standing < appliedLevel)
            {
                fallAfterLanding = true;
                pendingLanding = standing;
            }
            else ApplyLevel(standing);
            return true;
        }

        private Collider2D FindNewSupport(Vector2 feet, int keep)
        {
            int count = Physics2D.OverlapPoint(feet, pointFilter, pointResults);
            for (int i = 0; i < count; i++)
            {
                Collider2D c = pointResults[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (RuleFor(c) != Rule.Climb || IndexInSupports(c, keep) >= 0) continue;
                return c;
            }
            return null;
        }

        private bool OverlapsBody(Collider2D other)
        {
            for (int i = 0; i < solids.Length; i++)
            {
                if (solids[i] == null) continue;

                ColliderDistance2D distance = solids[i].Distance(other);
                if (distance.isValid && distance.isOverlapped) return true;
            }
            return false;
        }

        private static bool IsUnder(Collider2D support, Vector2 feet)
        {
            return support != null && support.OverlapPoint(feet);
        }

        private int IndexInSupports(Collider2D c, int limit)
        {
            for (int i = 0; i < limit && i < supports.Count; i++)
            {
                if (supports[i] == c) return i;
            }
            return -1;
        }

        // On the ground at a raised level: walking off the edge of what we stand on drops us a level, but only once the WHOLE body is off it.
        // Getting ON needs the middle of the body over the collider; staying ON only needs any part of the body over it. Letting go while the
        // body still overlaps would turn the collision back on inside the player, and the physics would shove them out: the snap.
        private void StepDownIfUnsupported()
        {
            Vector2 feet = FeetPoint;
            int keep = supports.Count;
            while (keep > 0 && !StillOn(supports[keep - 1], feet)) keep--;

            if (keep == supports.Count) return;

            if (fallEnabled) BeginFall(keep);
            else ReleaseSupportsTo(keep, true);
        }

        // Standing on it: the middle of the body is over it, or some part of the body still overlaps it.
        private bool StillOn(Collider2D support, Vector2 feet)
        {
            if (support == null) return false;
            return IsUnder(support, feet) || OverlapsBody(support);
        }

        // Lets go of every support above "keep": their collision comes back on.
        private void ReleaseSupportsTo(int keep, bool applyLevel)
        {
            for (int i = supports.Count - 1; i >= keep; i--)
            {
                if (supports[i] != null) SetPairIgnored(supports[i], false);
                supports.RemoveAt(i);
            }
            if (applyLevel) ApplyLevel(supports.Count);
        }

        // Moves the player to the layers of this level. Only things that are on the layer the player is on follow it: a child on
        // its own layer (a weapon hit box, a health bar on a UI sorting layer) is left alone.
        private void ApplyLevel(int newLevel)
        {
            if (newLevel == appliedLevel) return;
            appliedLevel = newLevel;

            int newPhysics = physicsByLevel[newLevel];
            if (newPhysics != currentPhysics)
            {
                FollowLayer(transform, currentPhysics, newPhysics);
                currentPhysics = newPhysics;
            }

            SetSortingLayer(DesiredSorting(newLevel));

            if (logLevels && tileMode)
            {
                Debug.Log("TopDownJump '" + name + "': now on level " + newLevel + " (" + world.LevelAt(newLevel).name + "), physics layer " +
                          LayerMask.LayerToName(currentPhysics) + ", sorting layer " + SortingLayer.IDToName(currentSorting) + ".", this);
            }

            if (LevelChanged != null) LevelChanged(newLevel);
        }

        // The sorting layer the player is drawn on while it is on this level.
        //   Player Above All Levels: its own top layer, except during a fall, when it takes the layer of the level it is passing.
        private int DesiredSorting(int level)
        {
            if (world != null && sortAboveAll && !(falling && fallFollowsLevels)) return topSorting;
            return sortingByLevel[level];
        }

        // Moves the player's renderers (only those on the player's own sorting layer; a health bar on a UI layer is left alone).
        private void SetSortingLayer(int newSorting)
        {
            if (newSorting == currentSorting) return;

            Renderer[] all = GetComponentsInChildren<Renderer>(true);   // not cached: other scripts add renderers (the glow) at runtime
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].sortingLayerID == currentSorting) all[i].sortingLayerID = newSorting;
            }

            // A Sorting Group (on the player or a child) draws everything under it on ITS layer, whatever its renderers say.
            SortingGroup[] groups = GetComponentsInChildren<SortingGroup>(true);
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i] == proxyGroup) continue;   // the jump copy is sorted by MirrorBody
                if (groups[i].sortingLayerID == currentSorting) groups[i].sortingLayerID = newSorting;
            }
            currentSorting = newSorting;
        }

        private static void FollowLayer(Transform t, int from, int to)
        {
            if (t.gameObject.layer == from) t.gameObject.layer = to;
            for (int i = 0; i < t.childCount; i++) FollowLayer(t.GetChild(i), from, to);
        }

        // ------------------------------------------------------------ falling

        // Lets go of everything above "keep" (the player is clear of it: that is why it is let go) and starts the drop. The layers do NOT change yet:
        // they step down one level at a time while the body falls, see FallStep.
        private void BeginFall(int keep)
        {
            ReleaseSupportsTo(keep, false);
            StartFall();
        }

        private void StartFall()
        {
            if (tileMode)
            {
                int landing = Mathf.Clamp(pendingLanding, 0, appliedLevel);
                if (landing < appliedLevel) BeginTileFall(landing, false, false);   // a jump already moved the player: no extra slide
                return;
            }

            if (appliedLevel <= supports.Count)
            {
                ApplyLevel(supports.Count);   // nothing to fall through
                return;
            }

            falling = true;
            fallFromLevel = appliedLevel;
            fallDepth = 0f;
            fallSpeed = 0f;
            blockedFor = 0f;
            fallHigh = 1f;
            fallShadowLift = supports.Count * heightPerLevel;

            if (!airborneOrder.Contains(this)) airborneOrder.Add(this);   // drawn above the sprites it falls past, like a jumper
            SetHittable(false);                                           // no hurt box in the air: a hit or a hazard tile does nothing

            if (FallStarted != null) FallStarted(fallFromLevel - supports.Count);
        }

        // Every frame of a fall. The player can steer while falling, so what is under the body is read again each frame: stepping off a lower
        // support makes the fall longer, and passing over a jump-on collider catches the fall on it.
        private void FallStep(float dt)
        {
            if (tileMode)
            {
                TileFallStep(dt);
                return;
            }

            Vector2 feet = FeetPoint;

            int keep = supports.Count;
            while (keep > 0 && !StillOn(supports[keep - 1], feet)) keep--;
            if (keep != supports.Count) ReleaseSupportsTo(keep, false);

            // The level this fall would end on right now: the supports still under the body, plus one if a jump-on collider is under the feet.
            Collider2D catchOn = FindNewSupport(feet, supports.Count);
            if (catchOn != null && supports.Count + 1 > appliedLevel) catchOn = null;   // never climbs while falling
            int landing = Mathf.Min(supports.Count + (catchOn != null ? 1 : 0), appliedLevel);

            // Gravity in levels per second squared, so that ONE level from rest takes "Fall Seconds Per Level".
            float gravity = 2f / (fallSecondsPerLevel * fallSecondsPerLevel);
            fallSpeed += gravity * dt;
            fallDepth += fallSpeed * dt;

            // The body steps down through the levels as it passes them, and its physics and sorting layers go with it. If the level below
            // is taken by something solid the fall waits at the edge of it, up to Blocked Landing Seconds; then it comes down anyway.
            int wanted = Mathf.Max(landing, fallFromLevel - Mathf.FloorToInt(fallDepth));
            while (appliedLevel > wanted)
            {
                int next = appliedLevel - 1;
                Collider2D landingOn = next == landing ? catchOn : null;

                if (blockedFor < blockedLandingSeconds && BlockedAtLevel(next, landingOn))
                {
                    blockedFor += dt;
                    fallDepth = Mathf.Min(fallDepth, fallFromLevel - appliedLevel + 0.99f);   // hold just above that level
                    break;
                }

                blockedFor = 0f;
                if (landingOn != null)
                {
                    SetPairIgnored(landingOn, true);   // what we land on is passable once we are on it, so it must not shove us
                    supports.Add(landingOn);
                }
                ApplyLevel(next);
            }

            // Caught by a jump-on collider on the very level the player is already on (stepping from one platform onto a neighbour): no level step
            // happened above, so it is made a support here, or the player would stand on a raised level with nothing registered under it.
            if (catchOn != null && appliedLevel == landing && supports.Count < landing)
            {
                SetPairIgnored(catchOn, true);
                supports.Add(catchOn);
            }

            // What the sprite and the shadow do. The sprite drops through the levels; the shadow sits on the level it will land on and
            // grows as the ground gets closer (it uses levels, not world units, so it works with Height Per Level at 0 too).
            float levelsLeft = Mathf.Max(0f, (fallFromLevel - landing) - fallDepth);
            visualBase = Mathf.Max(landing, fallFromLevel - fallDepth) * heightPerLevel;
            fallShadowLift = landing * heightPerLevel;
            fallHigh = Mathf.Clamp01(levelsLeft);

            if (appliedLevel <= landing && fallDepth >= fallFromLevel - landing) EndFall();
        }

        private void EndFall()
        {
            int levelsFallen = fallFromLevel - appliedLevel;

            falling = false;
            fallDepth = 0f;
            fallSpeed = 0f;
            fallHigh = 0f;
            blockedFor = 0f;
            visualBase = appliedLevel * heightPerLevel;
            cooldownLeft = cooldown;
            SetSortingLayer(DesiredSorting(appliedLevel));   // landed: back above everything (when the world says so)

            airborneOrder.Remove(this);
            SetHittable(true);   // before the damage: a player who is still "in the air" would take none

            if (logLevels && tileMode && probeFrames > 0)
            {
                Debug.Log("TopDownJump '" + name + "': fall of " + levelsFallen + " level(s) took " + (Time.realtimeSinceStartup - probeStartedAt).ToString("F2") +
                          " s over " + probeFrames + " frames. Slowest frame of the whole game: " + probeSlowestFrame.ToString("F1") +
                          " ms. This script's slowest work in one frame: sliding " + probeSlide.ToString("F2") + " ms, a level step " + probeLevelStep.ToString("F2") +
                          " ms, switching collisions " + probeColliders.ToString("F2") + " ms. (If those are tiny, the slowdown is somewhere else.)", this);
            }

            if (levelsFallen <= 0) return;

            ApplyFallDamage(levelsFallen);
            if (Fell != null) Fell(levelsFallen);
        }

        // Is something solid in the way of the body on this level's physics layer (so coming down onto it would shove the player out)?
        // "except" is the jump-on collider the fall is about to land on: it becomes passable the moment we are on it.
        private bool BlockedAtLevel(int level, Collider2D except)
        {
            ContactFilter2D filter = new ContactFilter2D();
            filter.useTriggers = false;
            filter.SetLayerMask(Physics2D.GetLayerCollisionMask(physicsByLevel[level]));

            for (int s = 0; s < solids.Length; s++)
            {
                if (solids[s] == null) continue;

                solids[s].Overlap(filter, fallOverlaps);
                for (int i = 0; i < fallOverlaps.Count; i++)
                {
                    Collider2D c = fallOverlaps[i];
                    if (c == null || c == except || c.transform.IsChildOf(transform)) continue;
                    if (IndexInSupports(c, supports.Count) >= 0) continue;   // what we stand on is passable
                    if (tileMode)
                    {
                        // The edge of a level (a cliff, or the outline of the hole a higher level leaves in the one below) is no obstacle to landing:
                        // in the air nothing touches it, and on the ground the world's rule decides.
                        int edgeLevel = world.LevelOfTilemap(c);
                        if (edgeLevel >= 0 && (edgeLevel > level || !world.ShouldCollide(level, edgeLevel, false))) continue;
                    }
                    lastBlocker = c;
                    return true;
                }
            }
            return false;
        }

        // Fall Damage: every level past the safe ones hurts, through CoopHealth like every other hit (so Invincible and the co-op rules still apply).
        // Scaled like the traps: Easy x0.5, Medium x1, Hard x2 (PVP always counts as Easy).
        private void ApplyFallDamage(int levelsFallen)
        {
            if (!fallDamage || health == null || !health.IsAlive) return;

            int hurting = levelsFallen - safeFallLevels;
            if (hurting <= 0) return;

            float amount = hurting * fallDamagePerLevel * DifficultyRules.TrapDamageScale;
            if (amount > 0f) health.ApplyDamage(amount);
        }

        // ------------------------------------------------------------ the world: levels read from the Tilemaps

        // Takes the level layers, the Tilemaps and the fall numbers from the TopDownLevelWorld (when Use World Settings is on).
        private void SetUpWorld()
        {
            if (!useWorldSettings) return;

            world = TopDownLevelWorld.Active;
            if (world == null) return;

            toggle = GetComponent<TopDownLevelToggle>();
            FallSettings cfg = world.SettingsFor(gameObject, toggle);
            fallEnabled = cfg.fallEnabled;
            fallSecondsPerLevel = Mathf.Max(0.05f, cfg.fallSecondsPerLevel);
            fallDamage = cfg.fallDamage;
            fallDamagePerLevel = cfg.damagePerLevel;
            safeFallLevels = cfg.safeFallLevels;
            heightPerLevel = cfg.heightPerLevel;
            blockedLandingSeconds = Mathf.Max(0.1f, cfg.blockedLandingSeconds);
            fallWhenUnsupported = cfg.fallWhenUnsupported;
            unsupportedDelay = Mathf.Max(0f, cfg.unsupportedDelay);
            fallDropDistance = Mathf.Max(0f, cfg.fallDropDistance);
            sortAboveAll = world.PlayerAboveAllLevels;
            fallFollowsLevels = world.FallFollowsLevels;

            tileMode = world.HasTilemaps;
            if (!tileMode)
            {
                Debug.LogWarning("TopDownJump on '" + name + "': the TopDownLevelWorld has no Tilemap on any level, so the player cannot read its level from the tiles " +
                                 "and uses the old collider rules (a jump-on collider has to have an AREA, an edge-only collider cannot be stood on). " +
                                 "Fill in \"Tilemap Name Contains\" on the world's levels.", this);
            }
        }

        // Levels = the world's levels. The player's own level is read from its physics layer, then its sorting layer; a player that is on neither
        // keeps the layers it started on as the ground. In tile mode the tiles under the feet correct it a moment after the start (see TileGroundStep).
        private void BuildWorldLevels()
        {
            int count = world.LevelCount;
            physicsByLevel = new int[count];
            sortingByLevel = new int[count];
            for (int i = 0; i < count; i++)
            {
                physicsByLevel[i] = world.PhysicsLayerOf(i);
                sortingByLevel[i] = world.SortingLayerIdOf(i);
            }

            int startPhysics = gameObject.layer;
            int startSorting = body != null ? body.sortingLayerID : 0;

            int level = world.LevelOfPhysicsLayer(startPhysics);
            if (level < 0 && body != null) level = world.LevelOfSortingLayer(startSorting);
            if (level < 0)
            {
                level = 0;
                physicsByLevel[0] = startPhysics;
                sortingByLevel[0] = startSorting;
            }

            topSorting = startSorting;
            airSortingByLevel = new int[count];
            for (int i = 0; i < count; i++) airSortingByLevel[i] = ResolveAirSorting(sortAboveAll ? topSorting : sortingByLevel[i]);

            currentPhysics = startPhysics;
            currentSorting = startSorting;
            appliedLevel = level;

            if (logLevels)
            {
                string layers = "";
                for (int i = 0; i < count; i++)
                {
                    layers += "\n   level " + i + " (" + world.LevelAt(i).name + "): physics layer \"" + LayerMask.LayerToName(physicsByLevel[i]) +
                              "\", sorting layer \"" + SortingLayer.IDToName(sortingByLevel[i]) + "\"";
                }
                Debug.Log("TopDownJump '" + name + "': starts on level " + level + ", physics layer \"" + LayerMask.LayerToName(startPhysics) +
                          "\", sorting layer \"" + SortingLayer.IDToName(startSorting) + "\". Player above all levels: " + sortAboveAll +
                          ". Own level edges block: " + world.OwnLevelEdgesBlock + ". The levels' layers:" + layers, this);
            }
        }

        // The player's solid body, as a box.
        private Bounds BodyBounds
        {
            get
            {
                if (solids != null && solids.Length > 0 && solids[0] != null) return solids[0].bounds;
                return new Bounds(rb.position, Vector3.one * 0.5f);
            }
        }

        // Is this collider the cliff / wall of the level ONE above the player? A jump passes it by itself, so nothing has to be listed in Jump On.
        // Never Jump Over still wins: the stage boundary and the walls stay solid.
        private bool CliffAbove(Collider2D c)
        {
            if (!tileMode || world.LevelOfTilemap(c) != appliedLevel + 1) return false;

            Renderer r = c.GetComponent<Renderer>();
            if (r == null) r = c.GetComponentInParent<Renderer>();
            return !neverJumpOver.Matches(c, r);
        }

        // Where a jump came down, from the tiles: -1 = too high to land on, otherwise the level to stand on.
        //   the middle of the body is over the NEXT level's tiles  ->  climb onto it (one level at most)
        //   two or more levels up                                  ->  refused
        //   otherwise                                              ->  any part of the body over this level's tiles keeps us on it; with none we come down to what is under us
        private int TileLandingLevel(Vector2 feet)
        {
            int from = appliedLevel;
            int centre = world.HeightAt(feet);

            if (centre > from + 1) return -1;
            if (centre > from) return from + 1;
            return Mathf.Min(world.HeightUnder(BodyBounds), from);
        }

        // Standing on the ground (not jumping, not falling).
        private void TileGroundStep(float dt)
        {
            // Just spawned, or moved by a door: read the level from the tiles under the feet. No jump and no fall for that.
            if (Time.time < resyncUntil)
            {
                int here = world.HeightAt(FeetPoint);
                if (here != appliedLevel)
                {
                    ApplyLevel(here);
                    visualBase = here * heightPerLevel;
                }
                lastGroundPosition = rb.position;
                hasLastGroundPosition = true;
                unsupportedFor = 0f;
                return;
            }

            // THE CLIFF. Higher ground can only be reached by a JUMP. If walking has put any part of the body over tiles of a higher level, the
            // body is put back (sliding along the cliff when it can move along it). This does not depend on the layer collision matrix, so it holds
            // whichever layers collide. A move longer than a few steps in one frame is a door or a spawn: that is not walking, and the level is
            // read from the tiles instead.
            Vector2 here2 = rb.position;
            if (world.HeightUnder(BodyBounds) > appliedLevel)
            {
                bool walked = hasLastGroundPosition && (here2 - lastGroundPosition).sqrMagnitude < TeleportDistance * TeleportDistance;
                if (walked)
                {
                    Vector2 slideX = new Vector2(here2.x, lastGroundPosition.y);
                    Vector2 slideY = new Vector2(lastGroundPosition.x, here2.y);
                    Vector2 putBack = lastGroundPosition;
                    if (BodyFreeAt(slideX, here2)) putBack = slideX;
                    else if (BodyFreeAt(slideY, here2)) putBack = slideY;

                    rb.position = putBack;
                    unsupportedFor = 0f;

                    if (logLevels && Time.time - cliffLogAt > 2f)
                    {
                        cliffLogAt = Time.time;
                        Debug.Log("TopDownJump '" + name + "': the body walked into higher ground (level " + world.HeightUnder(BodyBounds) +
                                  " tiles, it is on level " + appliedLevel + "). Walking up is not allowed, only a jump: put back.", this);
                    }
                    return;
                }

                int lowest = world.LowestHeightUnder(BodyBounds);
                if (lowest > appliedLevel)
                {
                    ApplyLevel(lowest);   // put there by a door or a spawn, wholly on higher ground
                    visualBase = lowest * heightPerLevel;
                }
                lastGroundPosition = here2;
                hasLastGroundPosition = true;
                unsupportedFor = 0f;
                return;
            }
            lastGroundPosition = here2;
            hasLastGroundPosition = true;

            if (appliedLevel <= 0 || !fallWhenUnsupported)
            {
                unsupportedFor = 0f;
                return;
            }

            if (logLevels)
            {
                int centreNow = world.HeightAt(FeetPoint);
                int bodyNow = world.HeightUnder(BodyBounds);
                if (centreNow != loggedCentre || bodyNow != loggedBody || appliedLevel != loggedLevel)
                {
                    loggedCentre = centreNow;
                    loggedBody = bodyNow;
                    loggedLevel = appliedLevel;
                    Debug.Log("TopDownJump '" + name + "': on level " + appliedLevel + "; the tile under the middle of the body is level " + centreNow +
                              ", the highest tile under any part of it is level " + bodyNow + ". It drops once that last number is below " + appliedLevel + ".", this);
                }
            }

            // Walking off the edge: the level drops only once the WHOLE body is off the tiles of this level (the same rule as before).
            int standing = Mathf.Min(world.HeightUnder(BodyBounds), appliedLevel);
            if (standing >= appliedLevel)
            {
                unsupportedFor = 0f;
                return;
            }

            unsupportedFor += dt;
            if (unsupportedFor < unsupportedDelay) return;

            unsupportedFor = 0f;
            if (fallEnabled) BeginTileFall(standing, false, true);
            else ApplyLevel(standing);
        }

        // Would the body, moved to this position, be clear of higher ground?
        private bool BodyFreeAt(Vector2 candidate, Vector2 current)
        {
            Bounds moved = BodyBounds;
            moved.center += (Vector3)(candidate - current);
            return world.HeightUnder(moved) <= appliedLevel;
        }

        private void BeginTileFall(int landing, bool forced, bool slides)
        {
            falling = true;
            fallFromLevel = appliedLevel;
            fallForcedLevel = forced ? landing : -1;
            fallDepth = 0f;
            fallSpeed = 0f;
            blockedFor = 0f;
            unsupportedFor = 0f;
            fallHigh = 0f;
            fallShadowLift = landing * heightPerLevel;
            fallDrops = slides && fallDropDistance > 0f;
            fallDropDone = 0f;
            blockedLogged = false;
            probeFrames = 0;
            probeStartedAt = Time.realtimeSinceStartup;
            probeSlowestFrame = probeSlide = probeLevelStep = probeColliders = 0.0;
            SetSortingLayer(DesiredSorting(appliedLevel));   // during the fall the layers are those of the level it passes

            if (logLevels)
            {
                Debug.Log("TopDownJump '" + name + "': falls from level " + fallFromLevel + " to level " + landing + (forced ? " (forced)" : "") + ".", this);
            }

            if (!airborneOrder.Contains(this)) airborneOrder.Add(this);   // drawn above the sprites it falls past, like a jumper
            SetHittable(false);                                           // no hurt box in the air

            if (FallStarted != null) FallStarted(fallFromLevel - landing);
        }

        // Every frame of a fall. The player can steer, so the tiles under the body are read again each frame: sliding off a lower step makes
        // the fall longer, passing over higher tiles catches it (it never climbs while falling).
        private void TileFallStep(float dt)
        {
            int ground = world.HeightUnder(BodyBounds);
            int landing = fallForcedLevel >= 0 ? Mathf.Min(fallForcedLevel, appliedLevel) : Mathf.Min(ground, appliedLevel);

            // Gravity in levels per second squared, so that ONE level from rest takes "Fall Seconds Per Level".
            float gravity = 2f / (fallSecondsPerLevel * fallSecondsPerLevel);
            fallSpeed += gravity * dt;
            fallDepth += fallSpeed * dt;

            // The body steps down through the levels as it passes them, and its physics and sorting layers go with it.
            int wanted = Mathf.Max(landing, fallFromLevel - Mathf.FloorToInt(fallDepth));
            while (appliedLevel > wanted)
            {
                int next = appliedLevel - 1;
                if (blockedFor < blockedLandingSeconds && BlockedAtLevel(next, null))
                {
                    if (!blockedLogged && lastBlocker != null)
                    {
                        blockedLogged = true;
                        Debug.Log("TopDownJump on '" + name + "': the fall to level " + next + " is held up by the collider '" + lastBlocker.name +
                                  "' (layer " + LayerMask.LayerToName(lastBlocker.gameObject.layer) + "). It lets go after " + blockedLandingSeconds + " s.", lastBlocker);
                    }
                    blockedFor += dt;
                    fallDepth = Mathf.Min(fallDepth, fallFromLevel - appliedLevel + 0.99f);   // hold just above that level
                    break;
                }

                blockedFor = 0f;
                double stepStart = NowMs();
                ApplyLevel(next);
                probeLevelStep = System.Math.Max(probeLevelStep, NowMs() - stepStart);
            }

            probeFrames++;
            probeSlowestFrame = System.Math.Max(probeSlowestFrame, Time.unscaledDeltaTime * 1000.0);

            // What is SEEN. The sprite is never lifted up and dropped (that looked like a hop): it SLIDES down the screen by "Fall Drop Distance" per
            // level, speeding up like a fall, and its layers change as it passes the levels. When the levels have a Height Per Level of their own,
            // the sprite also follows that height down.
            float levelsToFall = Mathf.Max(0.01f, fallFromLevel - landing);
            if (fallDrops)
            {
                double slideStart = NowMs();
                SlideDown(fallDropDistance * levelsToFall * Mathf.Clamp01(fallDepth / levelsToFall), landing);
                probeSlide = System.Math.Max(probeSlide, NowMs() - slideStart);
            }

            float levelsLeft = Mathf.Max(0f, levelsToFall - fallDepth);
            visualBase = heightPerLevel > 0f ? (landing + levelsLeft) * heightPerLevel : 0f;
            fallShadowLift = landing * heightPerLevel;
            fallHigh = heightPerLevel > 0f ? Mathf.Clamp01(levelsLeft) : 0f;

            if (appliedLevel <= landing && fallDepth >= fallFromLevel - landing) EndFall();
        }

        // Moves the body down the screen until it has slid "wanted" in total. It only moves where the spot is lower ground (nothing at or above the
        // level it lands on) and free of solid things; otherwise the fall carries on in place.
        private void SlideDown(float wanted, int landing)
        {
            float step = wanted - fallDropDone;
            if (step <= 0.0005f) return;

            Bounds moved = BodyBounds;
            moved.center += Vector3.down * step;
            if (world.HeightUnder(moved) > landing)
            {
                fallDrops = false;   // there is higher ground below (a wall of the level it left, or another level): stay where it is
                return;
            }

            ContactFilter2D filter = new ContactFilter2D();
            filter.useTriggers = false;
            filter.SetLayerMask(Physics2D.GetLayerCollisionMask(physicsByLevel[landing]));
            int hits = rb.Cast(Vector2.down, filter, dropHits, step);
            for (int i = 0; i < hits; i++)
            {
                Collider2D c = dropHits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (world.LevelOfTilemap(c) >= 0) continue;   // the edges of the levels are not touched in the air
                fallDrops = false;                           // a wall or a prop in the way: no slide
                return;
            }

            rb.position += Vector2.down * step;
            fallDropDone += step;
        }

        // ------------------------------------------------------------ drawing

        // After the Animator has chosen this frame's sprite.
        // Stops the body BEFORE it reaches higher ground: after every Update (so after the controller has set the velocity) and before the physics
        // step, a velocity that would carry the body over higher tiles in the next step loses that part. The body never overlaps the cliff, so
        // there is nothing to snap back, however fast it runs. A move along the cliff is kept.
        private void CliffGuard()
        {
            if (!tileMode || airborne || falling || world == null) return;
            if (Time.time < resyncUntil) return;

            Vector2 v = rb.linearVelocity;
            if (v.sqrMagnitude < 0.0001f) return;

            float look = Mathf.Max(Time.fixedDeltaTime, Time.deltaTime) * 1.25f;
            if (!HigherAfter(v * look)) return;

            bool xFree = Mathf.Approximately(v.x, 0f) || !HigherAfter(new Vector2(v.x, 0f) * look);
            bool yFree = Mathf.Approximately(v.y, 0f) || !HigherAfter(new Vector2(0f, v.y) * look);

            // Each part is free on its own but the two together run into the corner: keep the bigger one.
            if (xFree && yFree)
            {
                if (Mathf.Abs(v.x) >= Mathf.Abs(v.y)) yFree = false;
                else xFree = false;
            }

            rb.linearVelocity = new Vector2(xFree ? v.x : 0f, yFree ? v.y : 0f);
        }

        private bool HigherAfter(Vector2 move)
        {
            Bounds moved = BodyBounds;
            moved.center += (Vector3)move;
            return world.HeightUnder(moved) > appliedLevel;
        }

        private void LateUpdate()
        {
            CliffGuard();

            bool inAir = (airborne || falling) && drawAboveWhileAirborne;
            float lift = visualBase + arc;

            // A jump is drawn on the top layer. A fall that follows the levels is drawn on the layer of the level it passes instead (see DesiredSorting).
            bool onTop = inAir && !(falling && !airborne && world != null && sortAboveAll && fallFollowsLevels);

            // In the air the copy is shown even at ground height (take-off, a blocked landing): it is the one that is drawn on top.
            bool lifted = body != null && (lift > LiftEpsilon || inAir);

            if (lifted != proxyShown) SetLifted(lifted);
            if (lifted) MirrorBody(lift, onTop);

            LiftParts(lift);
            SortParts(onTop);
            UpdateShadow();
        }

        // Hide the Animator's renderer without touching its "enabled" (other scripts use that to blink the player) and show the copy.
        private void SetLifted(bool lifted)
        {
            proxyShown = lifted;
            body.forceRenderingOff = lifted;
            proxyGroup.gameObject.SetActive(lifted);
        }

        private void MirrorBody(float lift, bool inAir)
        {
            if (proxy.sprite != body.sprite) proxy.sprite = body.sprite;
            proxy.color = body.color;
            proxy.flipX = body.flipX;
            proxy.flipY = body.flipY;
            proxy.sharedMaterial = body.sharedMaterial;
            proxy.maskInteraction = body.maskInteraction;
            proxy.enabled = body.enabled;

            if (inAir)
            {
                proxyGroup.sortingLayerID = airSortingByLevel[appliedLevel];
                proxyGroup.sortingOrder = AirOrder;   // later take-off = higher
            }
            else
            {
                proxyGroup.sortingLayerID = body.sortingLayerID;
                proxyGroup.sortingOrder = body.sortingOrder;
            }
            proxy.transform.localPosition = LocalLift(proxyGroup.transform, lift);
        }

        // Parts that ride with the sprite (liftedParts) are drawn with it: while the sprite is in the air their renderers move to the air layer
        // and keep their order relative to the body; afterwards they go back to the layer the player is on (a new one if the landing climbed
        // a level). Renderers on some other layer (a UI element) are left alone, like everywhere else in this script.
        private void SortParts(bool inAir)
        {
            if (liftedParts == null || liftedParts.Length == 0) return;

            if (inAir)
            {
                if (!partsInAir) CaptureAirParts();
                partsInAir = true;

                int layer = airSortingByLevel[appliedLevel];
                int shift = AirOrder - (body != null ? body.sortingOrder : 0);
                for (int i = 0; i < airParts.Count; i++)
                {
                    if (airParts[i] == null) continue;
                    airParts[i].sortingLayerID = layer;
                    airParts[i].sortingOrder = shift + airPartOrders[i];
                }
            }
            else if (partsInAir)
            {
                for (int i = 0; i < airParts.Count; i++)
                {
                    if (airParts[i] == null) continue;
                    airParts[i].sortingLayerID = currentSorting;
                    airParts[i].sortingOrder = airPartOrders[i];
                }
                airParts.Clear();
                airPartOrders.Clear();
                partsInAir = false;
            }
        }

        private void CaptureAirParts()
        {
            airParts.Clear();
            airPartOrders.Clear();

            for (int i = 0; i < liftedParts.Length; i++)
            {
                if (liftedParts[i] == null) continue;

                Renderer[] found = liftedParts[i].GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < found.Length; r++)
                {
                    if (found[r].sortingLayerID != currentSorting) continue;
                    airParts.Add(found[r]);
                    airPartOrders.Add(found[r].sortingOrder);
                }
            }
        }

        // The shadow stays on the ground (or on top of what the player stands on) and shrinks the higher the sprite is.
        private void UpdateShadow()
        {
            if (shadow == null) return;

            // In a jump the shadow sits at the level the player stands on and shrinks with the arc. In a fall it sits on the level the player
            // will LAND on and is small while the ground is far, growing to full size at the landing.
            float high = falling ? fallHigh : (jumpHeight > 0f ? Mathf.Clamp01(arc / jumpHeight) : 0f);
            float shadowLift = falling ? fallShadowLift : visualBase;
            shadow.localScale = shadowBaseScale * Mathf.Lerp(1f, shadowShrink, high);
            shadow.localPosition = shadowBaseLocal + LocalLift(shadow.parent, shadowLift);

            if (shadowIsMade && shadowRenderer != null) shadowRenderer.enabled = airborne || falling;
        }

        // Other objects on the player rise by the same amount, from where they were when the lift began.
        private void LiftParts(float lift)
        {
            if (liftedParts == null || liftedParts.Length == 0) return;

            bool on = lift > LiftEpsilon;
            if (on && !partsLifted)
            {
                if (partBase == null || partBase.Length != liftedParts.Length) partBase = new Vector3[liftedParts.Length];
                for (int i = 0; i < liftedParts.Length; i++)
                {
                    if (liftedParts[i] != null) partBase[i] = liftedParts[i].localPosition;
                }
            }

            if (on || partsLifted)
            {
                for (int i = 0; i < liftedParts.Length; i++)
                {
                    Transform part = liftedParts[i];
                    if (part == null) continue;
                    part.localPosition = on ? partBase[i] + LocalLift(part.parent, lift) : partBase[i];
                }
            }
            partsLifted = on;
        }

        // "Up by this much in the world", expressed in the local space of a parent (which may be scaled).
        private static Vector3 LocalLift(Transform space, float height)
        {
            Vector3 up = Vector3.up * height;
            return space != null ? space.InverseTransformVector(up) : up;
        }
    }
}
