using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Cainos.PixelArtTopDown_Basic
{
    /// <summary>
    /// Anything that can be dropped to a lower level: the player's TopDownJump and every TopDownFaller.
    /// TopDownLevelWorld.DropAllTo and TopDownDropZone talk to this, so they work on the player and on everything else the same way.
    /// </summary>
    public interface ILevelFaller
    {
        /// <summary>0 = the ground, 1 = the first raised level, 2 = the second...</summary>
        int Level { get; }

        /// <summary>True while it is jumping or falling.</summary>
        bool IsInAir { get; }

        /// <summary>Drops it to <paramref name="level"/> as a fall. Returns false when there is nothing to fall to, or it is busy in the air.</summary>
        bool FallTo(int level);
    }

    /// <summary>
    /// How the TopDownLevelWorld decides WHICH things fall.
    ///   Everything  every moving thing (a Rigidbody2D that is not Static) falls, with no setup. Rules with Falls switched off and a toggle set to No are the exceptions.
    ///   Rules       only the things that match a rule in the Rules list fall (by tag, physics layer, sorting layer or script name).
    ///   MarkedOnly  only things that carry a TopDownLevelToggle fall. Nothing else is touched.
    ///   Off         nothing falls on its own. A toggle set to Yes still makes its object fall.
    /// </summary>
    public enum LevelWorldMode
    {
        Everything,
        Rules,
        MarkedOnly,
        Off
    }

    /// <summary>The three-way choice on a toggle: do what the world says, or force it on or off for one object.</summary>
    public enum FallChoice
    {
        FollowWorld,
        Yes,
        No
    }

    /// <summary>One step of the ladder: the layers a thing is moved to, and what holds a thing up on that level.</summary>
    [Serializable]
    public class WorldLevel
    {
        [Tooltip("Just a label for you.")]
        public string name = "Level";

        [Tooltip("Physics layer NAME of this level (the layer that collides with this level's walls). Empty = the same as the level below.")]
        public string physicsLayer = "";

        [Tooltip("Sorting layer NAME of this level. Empty = the same as the level below.")]
        public string sortingLayer = "";

        [Tooltip("What holds a thing up while it stands on this level: the colliders (platform, bridge, crate top...) that count as floor here. " +
                 "A thing that is NOT over one of them falls to the level below. EMPTY = this level counts as solid floor everywhere, so nothing falls off it on its own " +
                 "(drop zones, code and the player's own jump rules can still drop things). Ignored for the ground level.")]
        public JumpColliderFilter surface = new JumpColliderFilter();

        [Tooltip("The Tilemaps drawn at this height. A thing is standing on this level wherever one of them has a tile under it. " +
                 "Drag them in, or leave EMPTY and type part of their NAME in the box below. The ORDER of the levels in the list is what says higher and lower.")]
        public Tilemap[] tilemaps = new Tilemap[0];

        [Tooltip("Used when Tilemaps is empty: every Tilemap whose NAME contains this text (capitals do not matter) is on this level. " +
                 "For Tilemaps called Background / Middle / Top: Ground = Background, Level 1 = Middle, Level 2 = Top.")]
        public string tilemapNameContains = "";
    }

    /// <summary>
    /// Every number of the fall. The world has one set for everything (Defaults), a rule can have its own, and a TopDownLevelToggle can change a few of them
    /// for one object. These are plain numbers, so the same set drives the player's TopDownJump and every TopDownFaller.
    /// </summary>
    [Serializable]
    public class FallSettings
    {
        [Tooltip("ON: stepping off a raised level is a FALL: it drops level by level, its layers follow it down and a shadow shows where it will land. " +
                 "OFF: the old instant step down.")]
        public bool fallEnabled = true;

        [Tooltip("ON: a thing on a raised level falls as soon as nothing holds it up (see Surface on each level of the world). " +
                 "OFF: only code, drop zones and FallTo make it fall. Levels with an empty Surface never drop things on their own either way.")]
        public bool fallWhenUnsupported = true;

        [Tooltip("Seconds a thing may hang over the edge before it falls. A little delay stops flicker at the edge of a platform.")]
        [Min(0f)] public float unsupportedDelay = 0.1f;

        [Tooltip("Seconds one level takes to fall from rest. A longer fall speeds up, so two levels take about 1.4 times as long as one.")]
        [Min(0.05f)] public float fallSecondsPerLevel = 0.2f;

        [Tooltip("ON: landing from a fall hurts. Damage = (levels fallen - Safe Fall Levels) x Damage Per Level. OFF: falling never hurts.")]
        public bool fallDamage = false;

        [Tooltip("Damage for every level fallen past the safe ones. 5 is the same as one tick of the electric tiles.")]
        [Min(0f)] public float damagePerLevel = 5f;

        [Tooltip("This many levels can be fallen without damage. 0 = every level hurts.")]
        [Min(0)] public int safeFallLevels = 0;

        [Tooltip("ON: fall damage is scaled by the difficulty like the traps (Easy x0.5, Medium x1, Hard x2). The player always is. Foes and objects usually should not be.")]
        public bool scaleDamageByDifficulty = false;

        [Tooltip("For things WITHOUT a CoopHealth: the name of the method that takes the damage, called with SendMessage (the health system's is ApplyDamage). " +
                 "Things with a CoopHealth are hurt through it directly.")]
        public string damageMessage = "ApplyDamage";

        [Tooltip("How far the sprite is drawn higher for each level (world units). 0 = the layer changes but the sprite stays level with the ground. " +
                 "Use the same number as the player's Height Per Level so everything sits at the same height.")]
        [Min(0f)] public float heightPerLevel = 0f;

        [Tooltip("A landing that is blocked (the spot below is inside something solid) waits this long, then comes down anyway.")]
        [Min(0.1f)] public float blockedLandingSeconds = 1f;

        [Tooltip("How far DOWN the screen (world units, per level fallen) the player slides while it falls off a ledge, so the fall is SEEN: the cliff face is " +
                 "passed on the way down. Only a fall by walking off an edge slides (not one after a jump, which has its own arc, and not a drop zone). " +
                 "It only slides when the spot below is free and lower ground. 0 = the fall only changes layers.")]
        [Min(0f)] public float fallDropDistance = 0.5f;

        [Tooltip("Show a shadow on the level the thing will land on while it falls.")]
        public bool showShadow = true;

        [Tooltip("ON: the shadow is sized from the thing's sprite. OFF: Shadow Size is used.")]
        public bool fitShadowToSprite = true;

        [Tooltip("Shadow size in world units, when Fit Shadow To Sprite is OFF.")]
        public Vector2 shadowSize = new Vector2(0.8f, 0.4f);

        [Tooltip("How dark the shadow is.")]
        [Range(0f, 1f)] public float shadowOpacity = 0.35f;

        [Tooltip("How small the shadow is at the start of the fall (1 = it does not change). It grows to full size at the landing.")]
        [Range(0.2f, 1f)] public float shadowShrink = 0.6f;

        /// <summary>A copy, so a toggle can change numbers for one object without touching the world's.</summary>
        public FallSettings Clone()
        {
            return (FallSettings)MemberwiseClone();
        }
    }

    /// <summary>A rule of the world: which things it matches, whether they fall, and (optionally) numbers of their own.</summary>
    [Serializable]
    public class FallRule
    {
        [Tooltip("Just a label for you.")]
        public string name = "Rule";

        [Tooltip("Switch a rule off without deleting it.")]
        public bool enabled = true;

        [Tooltip("ON: the things this rule matches fall. OFF: the things this rule matches NEVER fall (an exception list: projectiles, moving platforms, a boss...). " +
                 "The first rule that matches a thing decides.")]
        public bool falls = true;

        [Tooltip("A thing matches when its tag is one of these.")]
        public string[] tags = new string[0];

        [Tooltip("A thing matches when it is on a ticked physics layer.")]
        public LayerMask physicsLayers;

        [Tooltip("Sorting layer NAMES. A thing matches when its sprite is on one of them.")]
        public string[] sortingLayers = new string[0];

        [Tooltip("Script (class) NAMES. A thing matches when it carries one of these scripts, or a script that inherits from one (type FoeController, no .cs). " +
                 "Names are matched as text, so a script that does not exist in your project is simply ignored.")]
        public string[] scriptNames = new string[0];

        [Tooltip("ON: the matched things use the world's Defaults. OFF: they use the Settings below.")]
        public bool useWorldSettings = true;

        [Tooltip("Used only when Use World Settings is OFF.")]
        public FallSettings settings = new FallSettings();

        public bool Matches(GameObject go)
        {
            if (!enabled || go == null) return false;

            if (physicsLayers.value != 0 && (physicsLayers.value & (1 << go.layer)) != 0) return true;

            if (tags != null && tags.Length > 0)
            {
                string tag = go.tag;
                for (int i = 0; i < tags.Length; i++)
                {
                    if (!string.IsNullOrEmpty(tags[i]) && tags[i] == tag) return true;
                }
            }

            if (sortingLayers != null && sortingLayers.Length > 0)
            {
                Renderer r = go.GetComponent<Renderer>();
                if (r == null) r = go.GetComponentInChildren<Renderer>();
                if (r != null)
                {
                    for (int i = 0; i < sortingLayers.Length; i++)
                    {
                        if (!string.IsNullOrEmpty(sortingLayers[i]) && sortingLayers[i] == r.sortingLayerName) return true;
                    }
                }
            }

            if (scriptNames != null && scriptNames.Length > 0)
            {
                MonoBehaviour[] parts = go.GetComponents<MonoBehaviour>();
                for (int p = 0; p < parts.Length; p++)
                {
                    if (parts[p] == null) continue;   // a script that is missing on the object

                    for (Type t = parts[p].GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                    {
                        for (int n = 0; n < scriptNames.Length; n++)
                        {
                            if (!string.IsNullOrEmpty(scriptNames[n]) && t.Name == scriptNames[n]) return true;
                        }
                    }
                }
            }

            return false;
        }
    }

    /// <summary>
    /// The one place that says how everything in the scene falls down a level. Put ONE in the scene. If there is none, a default one is made when the game starts.
    ///
    /// THREE WAYS TO SET IT UP, and they work together:
    ///
    ///   1. UNIVERSAL       Mode = Everything. Every moving thing (a Rigidbody2D that is not Static) falls, with no setup at all. The numbers are "Defaults" below.
    ///   2. THIS SCRIPT     Mode = Rules. Only what matches a rule falls, and a rule can have numbers of its own (foes drop slower, crates take damage...).
    ///                      A rule with "Falls" OFF is an exception list. Rules match by tag, physics layer, sorting layer or script name, so a script
    ///                      you cannot edit still gets picked up.
    ///   3. A TOGGLE        Put a TopDownLevelToggle on any object: it can force that object to fall (Yes) or not to fall (No) whatever the mode says,
    ///                      and change a few numbers for it. With Mode = MarkedOnly the toggle is the only thing that makes anything fall.
    ///
    ///   Order of the numbers:  toggle (if it changes them)  >  the rule that matches  >  Defaults.
    ///   Order of "does it fall": toggle Yes / No  >  a matching rule's Falls switch  >  Mode.
    ///
    /// WHAT MAKES A THING FALL
    ///   * It stands on a raised level and nothing holds it up any more (the Surface of that level, below).
    ///   * It touches a TopDownDropZone (a hole, a trapdoor, a bridge that gives way).
    ///   * Code: TopDownFaller.FallTo / Drop, TopDownJump.FallTo, or TopDownLevelWorld.DropAllTo(level) for the whole scene at once.
    ///   The player (TopDownJump) joins in when its "Use World Settings" is ticked: it then takes the levels and the fall numbers from here too.
    ///
    /// THINGS WITHOUT A RIGIDBODY (an item on the floor, a pick-up) are not found by "Everything", because walls and tiles would be found too.
    /// Give them a TopDownLevelToggle set to Yes.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class TopDownLevelWorld : MonoBehaviour
    {
        [Header("Who falls")]
        [Tooltip("Everything = every moving thing, no setup. Rules = only what matches a rule below. MarkedOnly = only things with a TopDownLevelToggle. Off = nothing on its own.")]
        [SerializeField] private LevelWorldMode mode = LevelWorldMode.Everything;
        [Tooltip("Everything / Rules: also pick up kinematic bodies (foes that are moved by script usually are).")]
        [SerializeField] private bool includeKinematicBodies = true;
        [Tooltip("Seconds between looks for new things that appeared (spawned foes, crates...). 0 = look once, when the scene starts. " +
                 "Things you spawn in code can be handed over at once with Adopt.")]
        [SerializeField, Min(0f)] private float rescanSeconds = 1f;
        [Tooltip("The rules, first match wins. They matter in Rules mode, and in every mode for the exceptions (Falls OFF) and for their own numbers.")]
        [SerializeField] private FallRule[] rules =
        {
            new FallRule { name = "Players", scriptNames = new[] { "TopDownJump", "TopDownCharacterController" } },
            new FallRule { name = "Foes", scriptNames = new[] { "FoeController" } }
        };

        [Header("The levels (ground first)")]
        [Tooltip("Element 0 = the ground, element 1 = the first level up, and so on. Names must exist in Project Settings > Tags and Layers " +
                 "(physics layer and sorting layer are separate lists). A thing's level is read from its physics layer, then its sprite's sorting layer.")]
        [SerializeField] private WorldLevel[] levels =
        {
            new WorldLevel { name = "Ground", physicsLayer = "Layer 1", sortingLayer = "Layer 1", tilemapNameContains = "Background" },
            new WorldLevel { name = "Level 1", physicsLayer = "Layer 2", sortingLayer = "Layer 2", tilemapNameContains = "Middleground" },
            new WorldLevel { name = "Level 2", physicsLayer = "Layer 3", sortingLayer = "Layer 3", tilemapNameContains = "Foreground" }
        };

        [Header("Colliders of the levels' Tilemaps")]
        [Tooltip("ON: when the game starts, the colliders of every level's Tilemap are merged so that only the OUTLINE (the edge of the level) can be touched. " +
                 "The tiles inside no longer have colliders, so nothing can be trapped between them.")]
        [SerializeField] private bool edgeOnlyColliders = true;
        [Tooltip("A thing only touches the edge of the level it is on and the edge of the level ABOVE it. The level below is ignored completely. " +
                 "OFF (normal): its own level's edge is ignored, so it can walk off the edge and fall one level; only the edge of the level ABOVE stops it. " +
                 "ON: its own level's edge stops it as well (a ledge it has to jump off, or drop through a drop zone).")]
        [SerializeField] private bool ledgeStopsWalkingOff = false;

        [Header("Drawing the player")]
        [Tooltip("ON: the player is drawn ABOVE every level's Tilemap (it keeps the sorting layer it started on) whichever level it stands on. " +
                 "OFF: it is drawn on the sorting layer of its level, so higher Tilemaps cover it.")]
        [SerializeField] private bool playerAboveAllLevels = true;
        [Tooltip("ON: while the player FALLS it is drawn on the sorting layer of the level it is passing, so it drops behind the higher Tilemaps. " +
                 "When it has landed it is drawn above everything again. Only used when Player Above All Levels is on.")]
        [SerializeField] private bool fallFollowsLevels = true;

        [Header("Defaults for everything that falls")]
        [SerializeField] private FallSettings defaults = new FallSettings();

        [Header("Debug")]
        [Tooltip("Prints a Console line for every thing that is picked up.")]
        [SerializeField] private bool logAdoptions = false;

        // ------------------------------------------------------------ the one in the scene

        private static TopDownLevelWorld active;
        private static bool shuttingDown;
        private static readonly List<ILevelFaller> fallers = new List<ILevelFaller>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            active = null;   // all of this survives between Play sessions when domain reload is switched off
            shuttingDown = false;
            fallers.Clear();
            Application.quitting -= HandleQuitting;
            Application.quitting += HandleQuitting;
        }

        private static void HandleQuitting()
        {
            shuttingDown = true;
        }

        /// <summary>
        /// The world of this scene. Found on first use; if the scene has none, one with the default settings is made.
        /// Null only in edit mode or while the game is closing.
        /// </summary>
        public static TopDownLevelWorld Active
        {
            get
            {
                if (active != null) return active;
                if (shuttingDown || !Application.isPlaying) return null;

                active = FindFirstObjectByType<TopDownLevelWorld>();
                if (active == null)
                {
                    GameObject go = new GameObject("TopDownLevelWorld");
                    active = go.AddComponent<TopDownLevelWorld>();
                    Debug.Log("TopDownLevelWorld: there is none in the scene, so one with the default settings was made. " +
                              "Add a TopDownLevelWorld to the scene to change them.");
                }
                active.EnsurePrepared();
                return active;
            }
        }

        /// <summary>Called by TopDownJump and TopDownFaller when they switch on, so DropAllTo can reach them.</summary>
        public static void Register(ILevelFaller faller)
        {
            if (faller != null && !fallers.Contains(faller)) fallers.Add(faller);
        }

        /// <summary>Called by TopDownJump and TopDownFaller when they switch off.</summary>
        public static void Unregister(ILevelFaller faller)
        {
            fallers.Remove(faller);
        }

        /// <summary>
        /// Drops everything that stands higher than <paramref name="level"/> down to it, the player included: a floor that collapses, a quake.
        /// Returns how many started to fall.
        /// </summary>
        public static int DropAllTo(int level)
        {
            int count = 0;
            for (int i = fallers.Count - 1; i >= 0; i--)
            {
                ILevelFaller faller = fallers[i];
                Component part = faller as Component;
                if (part == null) continue;   // destroyed

                if (faller.Level > level && faller.FallTo(level)) count++;
            }
            return count;
        }

        // ------------------------------------------------------------ levels

        private bool prepared;
        private int[] physicsIds;
        private int[] sortingIds;
        private Tilemap[][] mapsByLevel;    // the Tilemaps of every level, resolved once
        private Collider2D[][] collidersByLevel;   // the collider that is the edge of every level (the merged outline, or the Tilemap's own collider)

        /// <summary>Number of levels, the ground included (always at least 1).</summary>
        public int LevelCount
        {
            get
            {
                EnsurePrepared();
                return levels.Length;
            }
        }

        /// <summary>The level at this index (0 = the ground), with its layer names and its surface.</summary>
        public WorldLevel LevelAt(int level)
        {
            EnsurePrepared();
            return levels[Mathf.Clamp(level, 0, levels.Length - 1)];
        }

        /// <summary>The physics layer a thing on this level is moved to.</summary>
        public int PhysicsLayerOf(int level)
        {
            EnsurePrepared();
            return physicsIds[Mathf.Clamp(level, 0, physicsIds.Length - 1)];
        }

        /// <summary>The sorting layer id a thing's sprites are moved to on this level.</summary>
        public int SortingLayerIdOf(int level)
        {
            EnsurePrepared();
            return sortingIds[Mathf.Clamp(level, 0, sortingIds.Length - 1)];
        }

        /// <summary>What holds a thing up on this level (never null). An empty filter means "solid everywhere".</summary>
        public JumpColliderFilter SurfaceOf(int level)
        {
            return LevelAt(level).surface;
        }

        /// <summary>The level that uses this physics layer, or -1. When several levels share one layer, the lowest wins.</summary>
        public int LevelOfPhysicsLayer(int physicsLayer)
        {
            EnsurePrepared();
            for (int i = 0; i < physicsIds.Length; i++)
            {
                if (physicsIds[i] == physicsLayer) return i;
            }
            return -1;
        }

        /// <summary>The level that uses this sorting layer id, or -1. When several levels share one layer, the lowest wins.</summary>
        public int LevelOfSortingLayer(int sortingLayerId)
        {
            EnsurePrepared();
            for (int i = 0; i < sortingIds.Length; i++)
            {
                if (sortingIds[i] == sortingLayerId) return i;
            }
            return -1;
        }

        /// <summary>Safe to call any time and any number of times: the layer names are turned into ids once.</summary>
        public void EnsurePrepared()
        {
            if (prepared) return;
            prepared = true;

            if (levels == null || levels.Length == 0) levels = new WorldLevel[] { new WorldLevel { name = "Ground" } };
            if (defaults == null) defaults = new FallSettings();

            int count = levels.Length;
            physicsIds = new int[count];
            sortingIds = new int[count];

            for (int i = 0; i < count; i++)
            {
                if (levels[i] == null) levels[i] = new WorldLevel();
                WorldLevel level = levels[i];
                if (level.surface == null) level.surface = new JumpColliderFilter();

                physicsIds[i] = ResolvePhysicsLayer(level.physicsLayer, i > 0 ? physicsIds[i - 1] : 0, i);
                sortingIds[i] = ResolveSortingLayer(level.sortingLayer, i > 0 ? sortingIds[i - 1] : 0, i);
                level.surface.Prepare("TopDownLevelWorld level " + i, this);
            }

            ResolveTilemaps();
        }

        // ------------------------------------------------------------ the Tilemaps of each level (which level is higher, and what is under a point)

        /// <summary>True when at least one level has a Tilemap. Then a thing's level can be read from the tiles under it.</summary>
        public bool HasTilemaps { get; private set; }

        /// <summary>A thing's own level edge stops it (see Own Level Edges Block).</summary>
        public bool OwnLevelEdgesBlock { get { return ledgeStopsWalkingOff; } }

        /// <summary>The player is drawn above every level's Tilemap, whichever level it stands on.</summary>
        public bool PlayerAboveAllLevels { get { return playerAboveAllLevels; } }

        /// <summary>While falling, the player is drawn on the sorting layer of the level it passes.</summary>
        public bool FallFollowsLevels { get { return fallFollowsLevels; } }

        /// <summary>The Tilemaps of this level (never null).</summary>
        public Tilemap[] TilemapsOf(int level)
        {
            EnsurePrepared();
            return mapsByLevel[Mathf.Clamp(level, 0, mapsByLevel.Length - 1)];
        }

        /// <summary>
        /// The level whose Tilemap has a tile at this world point: the HIGHEST such level, or 0 (the ground) when there is none.
        /// This is the one place that says how high the floor is at a spot.
        /// </summary>
        public int HeightAt(Vector2 worldPoint)
        {
            EnsurePrepared();
            if (!HasTilemaps) return 0;

            for (int level = mapsByLevel.Length - 1; level > 0; level--)
            {
                Tilemap[] maps = mapsByLevel[level];
                for (int m = 0; m < maps.Length; m++)
                {
                    Tilemap tm = maps[m];
                    if (tm == null || !tm.gameObject.activeInHierarchy) continue;

                    Vector3Int cell = tm.WorldToCell(new Vector3(worldPoint.x, worldPoint.y, tm.transform.position.z));
                    cell.z = 0;
                    if (tm.HasTile(cell)) return level;
                }
            }
            return 0;
        }

        /// <summary>The LOWEST level under any part of a body: when this is above the level it is on, the whole body is over higher ground.</summary>
        public int LowestHeightUnder(Bounds body)
        {
            Vector3 c = body.center;
            Vector3 e = body.extents * 0.9f;

            int h = HeightAt(c);
            h = Mathf.Min(h, HeightAt(new Vector2(c.x - e.x, c.y - e.y)));
            h = Mathf.Min(h, HeightAt(new Vector2(c.x + e.x, c.y - e.y)));
            h = Mathf.Min(h, HeightAt(new Vector2(c.x - e.x, c.y + e.y)));
            h = Mathf.Min(h, HeightAt(new Vector2(c.x + e.x, c.y + e.y)));
            return h;
        }

        /// <summary>The highest level under ANY part of a body (its middle and its four corners, a little inside the edge).</summary>
        public int HeightUnder(Bounds body)
        {
            Vector3 c = body.center;
            Vector3 e = body.extents * 0.9f;

            int h = HeightAt(c);
            h = Mathf.Max(h, HeightAt(new Vector2(c.x - e.x, c.y - e.y)));
            h = Mathf.Max(h, HeightAt(new Vector2(c.x + e.x, c.y - e.y)));
            h = Mathf.Max(h, HeightAt(new Vector2(c.x - e.x, c.y + e.y)));
            h = Mathf.Max(h, HeightAt(new Vector2(c.x + e.x, c.y + e.y)));
            return h;
        }

        /// <summary>The level of the Tilemap this collider (or object) belongs to, or -1 when it is not on a level's Tilemap.</summary>
        public int LevelOfTilemap(Component part)
        {
            EnsurePrepared();
            if (!HasTilemaps || part == null) return -1;

            Tilemap tm = part.GetComponent<Tilemap>();
            if (tm == null) tm = part.GetComponentInParent<Tilemap>();
            if (tm == null) return -1;

            for (int level = 0; level < mapsByLevel.Length; level++)
            {
                Tilemap[] maps = mapsByLevel[level];
                for (int m = 0; m < maps.Length; m++)
                {
                    if (maps[m] == tm) return level;
                }
            }
            return -1;
        }

        // ------------------------------------------------------------ the edge of each level

        /// <summary>The colliders that are the edge of this level (never null).</summary>
        public Collider2D[] CollidersOfLevel(int level)
        {
            EnsurePrepared();
            if (collidersByLevel == null || level < 0 || level >= collidersByLevel.Length) return new Collider2D[0];
            return collidersByLevel[level];
        }

        /// <summary>
        /// Does something standing on bodyLevel touch the edge of colliderLevel?
        ///   its own level   -> yes when Own Level Edges Block is on
        ///   the level above -> yes (the cliff it has to jump up)
        ///   any other level -> no, the level below is ignored completely
        ///   in the air      -> no edge at all (it is flying over them)
        /// </summary>
        public bool ShouldCollide(int bodyLevel, int colliderLevel, bool inAir)
        {
            if (colliderLevel < 0) return true;
            if (inAir) return false;
            if (colliderLevel == bodyLevel) return ledgeStopsWalkingOff;
            return colliderLevel == bodyLevel + 1;
        }

        /// <summary>Switches the collision between the body's colliders and the edge of every level on or off to match ShouldCollide.</summary>
        public void ApplyLevelColliders(Collider2D[] body, int bodyLevel, bool inAir)
        {
            EnsurePrepared();
            if (collidersByLevel == null || body == null) return;

            for (int level = 0; level < collidersByLevel.Length; level++)
            {
                bool ignore = !ShouldCollide(bodyLevel, level, inAir);
                Collider2D[] edges = collidersByLevel[level];
                for (int e = 0; e < edges.Length; e++)
                {
                    if (edges[e] == null) continue;
                    for (int b = 0; b < body.Length; b++)
                    {
                        if (body[b] != null) Physics2D.IgnoreCollision(body[b], edges[e], ignore);
                    }
                }
            }
        }

        // Merges each level's Tilemap collider into one OUTLINE (edge only), so the tiles in the middle stop being obstacles.
        private void BuildLevelColliders()
        {
            collidersByLevel = new Collider2D[mapsByLevel.Length][];
            for (int level = 0; level < mapsByLevel.Length; level++)
            {
                List<Collider2D> edges = new List<Collider2D>();
                Tilemap[] maps = mapsByLevel[level];
                for (int m = 0; m < maps.Length; m++)
                {
                    Tilemap tm = maps[m];
                    if (tm == null) continue;

                    TilemapCollider2D tc = tm.GetComponent<TilemapCollider2D>();
                    if (tc == null) continue;   // this Tilemap has no collider

                    Collider2D edge = tc;
                    if (edgeOnlyColliders && Application.isPlaying)
                    {
                        CompositeCollider2D composite = tm.GetComponent<CompositeCollider2D>();
                        if (composite == null)
                        {
                            Rigidbody2D body = tm.GetComponent<Rigidbody2D>();
                            if (body == null) body = tm.gameObject.AddComponent<Rigidbody2D>();
                            body.bodyType = RigidbodyType2D.Static;
                            composite = tm.gameObject.AddComponent<CompositeCollider2D>();
                        }
                        composite.geometryType = CompositeCollider2D.GeometryType.Outlines;
                        composite.generationType = CompositeCollider2D.GenerationType.Synchronous;
                        tc.compositeOperation = Collider2D.CompositeOperation.Merge;
                        edge = composite;
                    }
                    edges.Add(edge);
                }
                collidersByLevel[level] = edges.ToArray();
            }
        }

        private void ResolveTilemaps()
        {
            int count = levels.Length;
            List<Tilemap>[] found = new List<Tilemap>[count];
            bool byName = false;

            for (int i = 0; i < count; i++)
            {
                found[i] = new List<Tilemap>();
                Tilemap[] dragged = levels[i].tilemaps;
                if (dragged != null && dragged.Length > 0)
                {
                    for (int m = 0; m < dragged.Length; m++)
                    {
                        if (dragged[m] != null) found[i].Add(dragged[m]);
                    }
                }
                else if (!string.IsNullOrEmpty(levels[i].tilemapNameContains))
                {
                    byName = true;
                }
            }

            if (byName)
            {
                Tilemap[] all = FindObjectsByType<Tilemap>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int m = 0; m < all.Length; m++)
                {
                    Tilemap tm = all[m];
                    if (tm == null || tm.name.StartsWith("Fake Shadow Tilemap", StringComparison.Ordinal)) continue;

                    for (int i = 0; i < count; i++)
                    {
                        WorldLevel level = levels[i];
                        if (level.tilemaps != null && level.tilemaps.Length > 0) continue;
                        if (string.IsNullOrEmpty(level.tilemapNameContains)) continue;
                        if (tm.name.IndexOf(level.tilemapNameContains, StringComparison.OrdinalIgnoreCase) < 0) continue;

                        found[i].Add(tm);
                        break;   // a Tilemap belongs to ONE level: the lowest whose name fits
                    }
                }
            }

            mapsByLevel = new Tilemap[count][];
            HasTilemaps = false;
            string report = "";
            for (int i = 0; i < count; i++)
            {
                mapsByLevel[i] = found[i].ToArray();
                if (mapsByLevel[i].Length > 0) HasTilemaps = true;

                report += "   " + i + " " + levels[i].name + ": " + mapsByLevel[i].Length + " Tilemap(s)";
                if (mapsByLevel[i].Length > 0)
                {
                    report += " [";
                    for (int m = 0; m < mapsByLevel[i].Length; m++) report += (m > 0 ? ", " : "") + mapsByLevel[i][m].name;
                    report += "]";
                }
                report += "\n";
            }

            if (HasTilemaps)
            {
                BuildLevelColliders();
                Debug.Log("TopDownLevelWorld: levels read from Tilemaps (lowest first):\n" + report, this);
            }
            else
            {
                Debug.LogWarning("TopDownLevelWorld: no level has a Tilemap, so nothing knows which level a thing is standing on. " +
                                 "Type part of each Tilemap's name in \"Tilemap Name Contains\" on every level (for example Background / Middle / Top), " +
                                 "or drag the Tilemaps in.\n" + report, this);
            }
        }

        private int ResolvePhysicsLayer(string layerName, int fallback, int index)
        {
            if (string.IsNullOrEmpty(layerName)) return fallback;

            int layer = LayerMask.NameToLayer(layerName);
            if (layer >= 0) return layer;

            Debug.LogWarning("TopDownLevelWorld: level " + index + " names a physics layer \"" + layerName + "\" that does not exist " +
                             "(Project Settings > Tags and Layers), so it keeps the layer of the level below.", this);
            return fallback;
        }

        private int ResolveSortingLayer(string layerName, int fallback, int index)
        {
            if (string.IsNullOrEmpty(layerName)) return fallback;

            int id;
            if (TopDownJump.TryGetSortingLayerId(layerName, out id)) return id;

            Debug.LogWarning("TopDownLevelWorld: level " + index + " names a sorting layer \"" + layerName + "\" that does not exist " +
                             "(Project Settings > Tags and Layers), so it keeps the sorting layer of the level below.", this);
            return fallback;
        }

        // ------------------------------------------------------------ who falls, and with which numbers

        /// <summary>Does this object fall? Toggle Yes / No first, then a matching rule's Falls switch, then the mode.</summary>
        public bool ShouldFall(GameObject go, TopDownLevelToggle toggle)
        {
            FallChoice choice = toggle != null ? toggle.Falls : FallChoice.FollowWorld;
            if (choice == FallChoice.No) return false;
            if (choice == FallChoice.Yes) return true;

            if (mode == LevelWorldMode.Off) return false;

            FallRule rule = FindRule(go);
            if (rule != null && !rule.falls) return false;

            switch (mode)
            {
                case LevelWorldMode.Everything: return true;
                case LevelWorldMode.Rules: return rule != null;
                case LevelWorldMode.MarkedOnly: return toggle != null;
                default: return false;
            }
        }

        /// <summary>
        /// The numbers for this object: the toggle's changes on top of the matching rule's own numbers on top of the Defaults.
        /// Treat the result as read-only: it can be the world's own set.
        /// </summary>
        public FallSettings SettingsFor(GameObject go, TopDownLevelToggle toggle)
        {
            FallSettings result = defaults;

            FallRule rule = FindRule(go);
            if (rule != null && !rule.useWorldSettings && rule.settings != null) result = rule.settings;

            if (toggle != null) result = toggle.ApplyTo(result);
            return result;
        }

        /// <summary>The first enabled rule that matches this object, or null.</summary>
        public FallRule FindRule(GameObject go)
        {
            if (rules == null) return null;

            for (int i = 0; i < rules.Length; i++)
            {
                FallRule rule = rules[i];
                if (rule != null && rule.Matches(go)) return rule;
            }
            return null;
        }

        // ------------------------------------------------------------ picking things up

        private readonly HashSet<EntityId> examined = new HashSet<EntityId>();
        private float rescanTimer;

        /// <summary>
        /// Gives this object a TopDownFaller if the world says it should fall. Returns it, or null when it should not (or it is the player,
        /// whose TopDownJump handles its own levels). Call it for things you spawn in code to skip the wait for the next look.
        /// </summary>
        public TopDownFaller Adopt(GameObject go)
        {
            if (go == null) return null;
            if (go.GetComponent<TopDownJump>() != null) return null;   // the jump owns this one's levels; it reads this world's numbers itself

            TopDownFaller existing = go.GetComponent<TopDownFaller>();
            if (existing != null) return existing;

            TopDownLevelToggle toggle = go.GetComponent<TopDownLevelToggle>();
            if (!ShouldFall(go, toggle)) return null;

            TopDownFaller faller = go.AddComponent<TopDownFaller>();
            if (logAdoptions) Debug.Log("TopDownLevelWorld: '" + go.name + "' now falls.", go);
            return faller;
        }

        /// <summary>Looks for moving things that do not fall yet. Runs by itself (see Rescan Seconds).</summary>
        public void Scan()
        {
            Rigidbody2D[] bodies = FindObjectsByType<Rigidbody2D>(FindObjectsSortMode.None);
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody2D rb = bodies[i];
                if (rb == null) continue;

                GameObject go = rb.gameObject;
                if (!examined.Add(go.GetEntityId())) continue;   // looked at before

                if (rb.bodyType == RigidbodyType2D.Static) continue;
                if (rb.bodyType == RigidbodyType2D.Kinematic && !includeKinematicBodies) continue;

                Adopt(go);
            }
        }

        private bool Scanning
        {
            get { return mode == LevelWorldMode.Everything || mode == LevelWorldMode.Rules; }
        }

        // ------------------------------------------------------------ setup

        private void Awake()
        {
            if (active != null && active != this)
            {
                Debug.LogWarning("TopDownLevelWorld on '" + name + "': there is already one in the scene ('" + active.name + "'). " +
                                 "Only that one is used; this one is switched off.", this);
                enabled = false;
                return;
            }

            active = this;
            EnsurePrepared();
        }

        private void Start()
        {
            if (Scanning) Scan();
            rescanTimer = rescanSeconds;
        }

        private void Update()
        {
            if (rescanSeconds <= 0f || !Scanning) return;

            rescanTimer -= Time.deltaTime;
            if (rescanTimer > 0f) return;

            rescanTimer = rescanSeconds;
            Scan();
        }

        private void OnDestroy()
        {
            if (active == this) active = null;
        }
    }
}
