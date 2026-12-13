using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Serialization;
using UnityEngine.Tilemaps;
using Ilumisoft.HealthSystem;

// NOTE: no "using System;" on purpose. It makes "Random" ambiguous with UnityEngine.Random.

/// <summary>
/// The look and sound of lava and water tiles. Put it on ONE empty object in the scene (FloorManager finds the same tiles
/// it hurts with, so what glows is exactly what burns). It builds everything else by itself: no prefabs, NO MATERIAL TO MAKE,
/// nothing to wire up except the sound clips. (The glow materials are made from HazardGlow.shader while the game runs.
/// Don't put that shader on your Tilemaps: this script uses it on its own sprites.)
///
///   GLOW        a fake light for a top-down sprite game, in two soft layers baked from the tile shapes: a main colour and a
///               brighter highlight colour that breathe out of step, so bright patches seem to drift over the pool. The light BLEEDS
///               out of the pool onto the tiles around it ("Glow Bleed", in tiles) but never onto or past a wall: it is cut off clean
///               at the wall's edge and does not wrap through it. It is drawn in front of the characters, so a player standing in
///               lava is lit by it. "Opacity" on Lava and Water and "Glow Opacity (all)" set how strong it is.
///               Tick "Glow Always" on Lava and / or Water to stop the breathing: the glow then stays on at a steady strength.
///               By default it is drawn as a plain see-through overlay: nothing to set up, and it can't disturb your cameras.
///               OPTIONAL and experimental: tick "Shader Glow" to draw it with HazardGlow.shader instead, for a brighter ADDITIVE
///               light or a SOFT LIGHT that tints the art underneath (see "Glow Mode"). How that looks depends on your render pipeline
///               and camera setup. If anything looks wrong, untick it.
///   PARTICLES   small square pieces that take the colour of a random pixel of the tile's own sprite and hop out of the tile:
///               slowly, at random times, with no help from anybody (AMBIENT); a few on EVERY STEP a player takes on it; and a
///               bigger splash when a player steps in. Every kind has its own level: Off / Low / Medium / High.
///               Pieces are drawn in front of the characters, but they never land on or pass over a wall.
///   SOUND       a step sound on every step over lava or water, and a splash sound when they step in. Put clips into
///               "Step Clips" / "Splash Clips" on Lava and Water; one is picked at random each time. If only one of the two lists
///               has clips, it is used for both.
///
/// A STEP is a fixed distance walked on the tile (see "Step Distance"), so running makes quicker steps, standing still makes none.
///
/// Every part has its own switch. All of them can be changed while the game runs, or from code on this component
/// (for example from a settings menu): EffectsEnabled, GlowEnabled, ParticlesEnabled, SoundEnabled.
///
/// PAUSE: like the foes, everything holds still while the game is held: PauseManager's offline pause (PauseManager.IsFrozen),
/// the stairs menu / notebook (FoeController.IsPaused, MenuController.IsOpen) or Time.timeScale at 0. Pieces freeze in mid-hop,
/// the glow stops breathing, no new sound starts and sounds already playing are paused, then all of it carries on.
/// ONLINE multiplayer keeps running behind the pause menu (PauseManager.IsFrozen is false there), the same as the foes do.
/// You can also drag this component into PauseManager's "World Scripts": it holds still when switched off too.
///
/// WALLS AND LAYERS: the effects are drawn on the players' sorting layer, a little above the highest player, so pieces and glow
/// can go in front of the characters. Walls are found by themselves (Tilemaps with a solid Tilemap Collider 2D); a piece is never
/// started in a wall or sent through one, and the glow stops at walls. If a wall Tilemap is drawn in front of the players,
/// the effects are kept just below it. If something that is not a wall gets taken for one (a player stands on lava "inside" it),
/// it is dropped from the walls after half a second and a warning tells you which Tilemap it was. Fill in "Wall Tilemaps" and / or
/// "Wall Mask" to set the walls yourself.
///
/// ALIGNMENT: the glow is laid on the tile GRID, then moved by however far the tile art is drawn from its grid cell (a Tilemap draws
/// a sprite's pivot on its "Tile Anchor", so a sprite with a corner pivot sits off its cell). If the glow still sits a little off, use
/// "Glow Offset" (world units) to nudge it.
///
/// If something does not show up, look at the one line this script writes to the Console when it starts: it says how many lava and
/// water tiles it found, which Tilemaps count as walls, where it draws, and whether the glow shader was found.
///
/// Sprite textures do NOT need Read/Write enabled: if a texture can't be read directly, the colours are read back from the GPU.
/// Test: in Play mode, right-click this component's header > "Rebuild Now" after you change tiles by hand.
///
/// PERFORMANCE: baking the glow into textures is the expensive part, so it is done as little as possible.
///   * A tile change only causes a rebuild if it can change the glow: a cell becoming or ceasing to be lava / water, or a wall (or, with
///     "Glow Only Over Tiles", a floor tile) changing right next to a pool. Tiles that are repainted, tinted or animated by other scripts
///     all the time no longer re-read and re-bake everything. Rebuilds are also spaced "Min Rebuild Seconds" apart.
///   * The glow is baked in blocks of 16 x 16 tiles. A rebuild only QUEUES them; each frame a few milliseconds of the queue are baked
///     ("Bake Budget Ms"), the blocks nearest the camera first. Behind a black screen (a floor change) the budget is raised.
///   * A block remembers what it was baked from. A rebuild that finds the same tiles around it leaves the block alone. The old glow of
///     a block stays on show until its new one is ready.
///   * Every glow quad is cut down to the part that is actually lit, so a small puddle is not a big see-through rectangle.
/// </summary>
[DisallowMultipleComponent]
public class HazardTileFx : MonoBehaviour
{
    // ------------------------------------------------------------ types

    /// <summary>How busy an effect is. Off = nothing, Low = half as often, Medium = as set below, High = twice as often.</summary>
    public enum FxLevel { Off, Low, Medium, High }

    /// <summary>How the glow is mixed into the picture.</summary>
    public enum GlowMode
    {
        Additive,               // the light is added to what is underneath: hot and bright
        SoftLight,              // the light tints and brightens the art underneath, keeping its detail
        SoftLightAndAdditive    // soft light for the main colour, additive for the shimmering highlight
    }

    /// <summary>Everything that can be set for ONE kind of tile (shown once for Lava and once for Water).</summary>
    [System.Serializable]
    public class Look
    {
        [Tooltip("Switches everything for this kind of tile off: glow, particles and sound.")]
        public bool enabled = true;

        [Header("Glow")]
        [Tooltip("The fake light over the tiles.")]
        public bool glow = true;
        [Tooltip("The main colour of the light.")]
        public Color glowColour = Color.white;
        [Tooltip("The second, brighter colour of the light. It shimmers in and out over the main colour.")]
        public Color glowHighlight = Color.white;
        [Tooltip("Opacity of the glow for this kind of tile: 0 = invisible, 1 = as strong as it gets. 0.3 to 0.8 looks good.")]
        [FormerlySerializedAs("glowStrength")]
        [Range(0f, 1f)] public float glowOpacity = 0.6f;
        [Tooltip("ON: the glow never breathes. It stays on at a steady strength (the Opacity above), with no fading in and out. " +
                 "Glow Pulse and Glow Pulse Seconds are ignored while this is ticked. OFF: the glow breathes as set below.")]
        public bool glowAlways = false;
        [Tooltip("How much the whole glow breathes. 0 = steady, 1 = fades almost out and back. Ignored when Glow Always is ticked.")]
        [Range(0f, 1f)] public float glowPulse = 0.35f;
        [Tooltip("Seconds for one slow breath of the glow. Ignored when Glow Always is ticked.")]
        [Min(0.2f)] public float glowPulseSeconds = 3.5f;

        [Header("Particles")]
        [Tooltip("How often a piece hops out of the tiles on its own (slow, at random times). Only tiles on screen are used.")]
        public FxLevel ambientLevel = FxLevel.Medium;
        [Tooltip("How many pieces pop out on every STEP on this tile, and how big the splash is when a player steps in.")]
        public FxLevel walkingLevel = FxLevel.Medium;
        [Tooltip("The colour of a piece if the tile's sprite pixels can't be read at all.")]
        public Color fallbackColour = Color.white;

        [Header("Sound")]
        [Tooltip("Step sound and splash sound on or off for this tile.")]
        public bool sound = true;
        [Tooltip("Played on every step on this tile. One is picked at random. Empty = the splash clips are used; both empty = silent.")]
        public AudioClip[] stepClips;
        [Tooltip("Played when a player steps onto this tile. Empty = the step clips are used.")]
        public AudioClip[] splashClips;
        [Tooltip("Random volume between these two.")]
        public Vector2 volume = new Vector2(0.6f, 0.9f);
        [Tooltip("Random pitch between these two (1 = normal).")]
        public Vector2 pitch = new Vector2(0.92f, 1.08f);
    }

    // ------------------------------------------------------------ inspector

    [Header("Switches (can be changed while playing)")]
    [Tooltip("Master switch. Off = no glow, no particles, no sound.")]
    [SerializeField] private bool effectsEnabled = true;
    [Tooltip("The fake light over the tiles.")]
    [SerializeField] private bool glowEnabled = true;
    [Tooltip("The pieces that hop out of the tiles (ambient, steps and splash).")]
    [SerializeField] private bool particlesEnabled = true;
    [Tooltip("Step and splash sounds.")]
    [SerializeField] private bool soundEnabled = true;
    [Tooltip("ON: the glow is drawn in front of the characters, so a player standing in lava is lit by it. " +
             "OFF: the glow sits on the tiles, behind the characters.")]
    [SerializeField] private bool glowOverCharacters = true;

    [Header("Lava")]
    [SerializeField] private Look lava = NewLavaLook();

    [Header("Water")]
    [SerializeField] private Look water = NewWaterLook();

    [Header("Glow: look")]
    [Tooltip("OFF (default): the glow is a plain see-through overlay. ON: it is drawn with HazardGlow.shader, which gives the Additive and Soft Light modes below. " +
             "Experimental: how it looks depends on your render pipeline and cameras. If anything looks wrong, untick it.")]
    [SerializeField] private bool shaderGlow = false;
    [Tooltip("Only used with Shader Glow ticked. Additive = hot and bright. Soft Light = tints and brightens the art underneath, keeping its detail. " +
             "Both = soft light plus an additive shimmer.")]
    [SerializeField] private GlowMode glowMode = GlowMode.Additive;
    [Tooltip("Opacity of ALL glow, on top of the Opacity of Lava and Water. 1 = as set there, 0 = no glow at all.")]
    [SerializeField, Range(0f, 1f)] private float glowOpacityAll = 1f;
    [Tooltip("0 = smooth light. 3 to 8 = the light is cut into that many hard steps of brightness, which suits pixel art.")]
    [SerializeField, Range(0, 8)] private int glowBands = 0;

    [Header("Glow: bleed and shape")]
    [Tooltip("How far the light reaches OUT of the lava / water onto the tiles around it, in tiles. 0 = it stays exactly on the lava / water tiles. " +
             "It is cut off at walls and never goes through them.")]
    [SerializeField, Range(0f, 3f)] private float glowBleed = 1f;
    [Tooltip("ON: the light only bleeds onto tiles that exist (floor), not onto empty space around the map. " +
             "Turn it OFF if your floor is not made of tiles (a background sprite, for example).")]
    [SerializeField] private bool glowOnlyOverTiles = true;
    [Tooltip("Smooths the glow, in tiles. Fine detail in the shape of the edge is rounded off by this. 0 = no smoothing.")]
    [SerializeField, Range(0f, 1.5f)] private float glowEdgeSoftness = 0.35f;
    [Tooltip("Resolution of the baked glow, in pixels per tile. Higher is smoother but uses more memory.")]
    [SerializeField, Range(2, 16)] private int glowTexelsPerTile = 8;
    [Tooltip("Nudges the whole glow, in world units, if it sits a little off the tile art. It is already moved to match how the tiles are drawn.")]
    [SerializeField] private Vector2 glowOffset = Vector2.zero;
    [Tooltip("Only used with Shader Glow ticked. The glow shader (HazardGlow.shader). It fills itself in the Editor when the file is in your project. " +
             "Leave it in the field so it ships in builds. Empty and not found = the plain overlay instead.")]
    [SerializeField] private Shader glowShader;

    [Header("Particles: the hop")]
    [Tooltip("Pixels per Unity unit of your sprites (Pixel Art Top Down uses 32). Sizes, distances and heights below are in pixels.")]
    [SerializeField, Min(1f)] private float pixelsPerUnit = 32f;
    [Tooltip("The most pieces alive at once. A new hop is simply skipped when they are all busy.")]
    [SerializeField, Range(4, 256)] private int maxPieces = 64;
    [Tooltip("Size of a piece in pixels. Every piece rolls its own random size between these two.")]
    [SerializeField] private Vector2 pieceSizePixels = new Vector2(2f, 3.5f);
    [Tooltip("How far a piece travels sideways, in pixels (random between the two). Cut short by walls.")]
    [SerializeField] private Vector2 hopDistancePixels = new Vector2(6f, 18f);
    [Tooltip("How high a piece jumps at the top of its hop, in pixels (random between the two). Lowered under walls.")]
    [SerializeField] private Vector2 hopHeightPixels = new Vector2(5f, 12f);
    [Tooltip("When a piece starts to fade, as a fraction of its hop. 0.5 = solid for the first half, then fading out.")]
    [SerializeField, Range(0f, 1f)] private float fadeStartsAt = 0.5f;

    [Header("Splashes (by themselves, every few seconds)")]
    [Tooltip("Seconds between two splashes of one kind on screen. Ambient Level High halves it, Low doubles it.")]
    [SerializeField] private Vector2 splashEverySeconds = new Vector2(1.5f, 3f);
    [SerializeField] private Vector2Int splashDroplets = new Vector2Int(8, 12);
    [SerializeField] private Vector2 splashDropletPixels = new Vector2(3f, 5f);
    [SerializeField] private Vector2 splashReachPixels = new Vector2(8f, 22f);
    [SerializeField] private Vector2 splashHeightPixels = new Vector2(10f, 26f);
    [SerializeField] private Vector2 splashSeconds = new Vector2(0.5f, 0.9f);
    [Tooltip("How far the droplets are lifted from the tile's colour towards the Glow Highlight colour, so they stand out.")]
    [SerializeField, Range(0f, 1f)] private float splashBrighten = 0.65f;

    [Header("Glow: fade in and out")]
    [Tooltip("The glow fades right in and right out again. While ticked, Glow Always, Glow Pulse and Glow Pulse Seconds are ignored.")]
    [SerializeField] private bool glowFades = true;
    [SerializeField, Min(0.4f)] private float glowFadeCycleSeconds = 2f;
    [SerializeField, Range(0f, 1f)] private float glowFadeLowest = 0.05f;

    [Header("Particles: steps and splash")]
    [Tooltip("How many pieces pop out on every step, at Medium (random between the two).")]
    [SerializeField] private Vector2Int stepPieces = new Vector2Int(2, 4);
    [Tooltip("How many pieces the splash has when a player steps onto the tile, at Medium (random between the two).")]
    [SerializeField] private Vector2Int splashPieces = new Vector2Int(5, 8);
    [Tooltip("How long a step or splash hop lasts, in seconds.")]
    [SerializeField] private Vector2 walkingHopSeconds = new Vector2(0.5f, 0.9f);

    [Header("Steps (sound and particles)")]
    [Tooltip("One step is this far walked over the tile (world units). Every step plays a sound and pops pieces. Smaller = quicker steps.")]
    [SerializeField, Min(0.05f)] private float stepDistance = 0.5f;
    [Tooltip("Steps never come closer together than this (seconds).")]
    [SerializeField, Min(0f)] private float minStepSeconds = 0.12f;
    [Tooltip("0 = plays at full volume everywhere (right for a 2D game), 1 = fades with distance from the AudioListener.")]
    [SerializeField, Range(0f, 1f)] private float spatialBlend = 0f;
    [Tooltip("Optional. Send the sounds through this Audio Mixer group (e.g. your SFX group) so the volume sliders affect them.")]
    [SerializeField] private AudioMixerGroup mixerGroup;

    [Header("Walls and layers")]
    [Tooltip("Tilemaps that are walls. Leave EMPTY to find them by themselves: every Tilemap with a solid (not trigger) Tilemap Collider 2D or Composite Collider 2D that has no lava or water.")]
    [SerializeField] private Tilemap[] wallTilemaps;
    [Tooltip("Optional: walls built from prefabs or plain colliders. Colliders on these layers also block the pieces. Nothing = off.")]
    [SerializeField] private LayerMask wallMask = 0;
    [Tooltip("Pieces keep this far from a wall (world units), so even a piece with some size never touches one.")]
    [SerializeField, Min(0f)] private float wallPadding = 0.1f;
    [Tooltip("How many sorting orders above the highest player the effects are drawn. They are kept below any wall that is drawn in front of the players.")]
    [SerializeField, Min(1)] private int sortingOrdersAbovePlayers = 2;

    [Header("Housekeeping")]
    [Tooltip("Writes one line to the Console describing what was found (tile counts, walls, layers, glow). Handy when something doesn't show up.")]
    [SerializeField] private bool logSetup = true;
    [Tooltip("Only used when there is no FloorManager in the scene: a tile is lava when its name contains this.")]
    [SerializeField] private string fallbackLavaName = "lava";
    [Tooltip("Only used when there is no FloorManager in the scene: a tile is water when its name contains this.")]
    [SerializeField] private string fallbackWaterName = "water";
    [Tooltip("How often the scene's Tilemaps are checked for a change (a new floor, a changed tile), in seconds.")]
    [SerializeField, Min(0.2f)] private float rescanSeconds = 1f;
    [Tooltip("Re-reading the tiles never happens more often than this, in seconds, however often tiles change.")]
    [SerializeField, Min(0.1f)] private float minRebuildSeconds = 0.5f;
    [Tooltip("The glow is baked in small pieces. This is how many milliseconds per frame may go on baking (a piece that was started is always finished). " +
             "Lower = smoother game, and the glow takes a little longer to appear after a change. It is raised by itself behind a black screen.")]
    [SerializeField, Range(0.5f, 16f)] private float bakeBudgetMs = 3f;

    // ------------------------------------------------------------ public

    public bool EffectsEnabled { get { return effectsEnabled; } set { effectsEnabled = value; } }
    public bool GlowEnabled { get { return glowEnabled; } set { glowEnabled = value; } }
    public bool ParticlesEnabled { get { return particlesEnabled; } set { particlesEnabled = value; } }
    public bool SoundEnabled { get { return soundEnabled; } set { soundEnabled = value; } }

    /// <summary>Opacity of all the glow, 0 to 1 (the "Glow Opacity (all)" slider).</summary>
    public float GlowOpacity { get { return glowOpacityAll; } set { glowOpacityAll = Mathf.Clamp01(value); } }

    /// <summary>Re-reads every Tilemap on the next frame. Only needed if tiles are changed in a way Unity doesn't report.</summary>
    [ContextMenu("Rebuild Now")]
    public void RebuildNow()
    {
        purgeGlow = true;   // throw the baked glow away too, so everything is made again from scratch
        dirty = true;
    }

    // The starting look of each kind of tile. Water is a LIGHT cyan on purpose: a see-through overlay in the same blue as the water
    // can't be seen on it, while a pale one lights it up.
    private static Look NewLavaLook()
    {
        return new Look
        {
            glowColour = new Color(1f, 0.4f, 0.06f),
            glowHighlight = new Color(1f, 0.8f, 0.3f),
            glowOpacity = 0.7f,
            fallbackColour = new Color(1f, 0.5f, 0.1f)
        };
    }

    private static Look NewWaterLook()
    {
        return new Look
        {
            glowColour = new Color(0.35f, 0.75f, 1f),
            glowHighlight = new Color(0.85f, 0.98f, 1f),
            glowOpacity = 0.8f,
            fallbackColour = new Color(0.5f, 0.8f, 1f)
        };
    }

    /// <summary>Puts the glow colours, opacity and breathing of Lava and Water back to their starting values. Sounds and levels are not touched.
    /// Use it on a component that was added before these values changed (a scene keeps the old values): right-click the header.</summary>
    [ContextMenu("Reset Glow Colours and Opacity (Lava and Water)")]
    public void ResetGlowLook()
    {
        CopyGlowSettings(NewLavaLook(), lava);
        CopyGlowSettings(NewWaterLook(), water);
        dirty = true;
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    private static void CopyGlowSettings(Look source, Look target)
    {
        target.glow = source.glow;
        target.glowColour = source.glowColour;
        target.glowHighlight = source.glowHighlight;
        target.glowOpacity = source.glowOpacity;
        target.glowAlways = source.glowAlways;
        target.glowPulse = source.glowPulse;
        target.glowPulseSeconds = source.glowPulseSeconds;
        target.fallbackColour = source.fallbackColour;
    }

#if UNITY_EDITOR
    // In the Editor the glow shader is picked up by itself (by name), so there is nothing to drag in. The reference stays
    // in the field, which is what gets the shader into a build.
    private void Reset()
    {
        FindGlowShaderInEditor();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying) FindGlowShaderInEditor();
    }

    private void FindGlowShaderInEditor()
    {
        if (glowShader != null) return;

        Shader found = Shader.Find(GlowShaderName);
        if (found == null) return;

        glowShader = found;
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif

    // ------------------------------------------------------------ state

    private const string GlowShaderName = "Sprites/Hazard Glow";
    private const int Lava = 0;
    private const int Water = 1;
    private const int None = -1;
    private const int Dynamic = -2;                // (tile kinds only) the name says nothing, so the sprite on each cell has to be looked at
    private const int KindCount = 2;
    private const int MaxPlayers = 4;
    private const int GlowLayers = 2;              // the main layer (0) and the highlight layer (1)
    private const int BlockTiles = 16;             // the glow is baked in blocks of 16 x 16 tiles, so empty space costs nothing and one block is quick
    private const float Unreached = 1e9f;          // "the light has not got here" in the distance maps
    private const float TeleportDistance = 1.5f;   // moving further than this in one frame is a teleport, not a step
    private const float MinMove = 0.002f;          // smaller moves are physics jitter, not walking
    private const float WallDoubtSeconds = 0.5f;   // a "wall" a player stands in for this long is not a wall

    // One baked block of light over a pool (a main layer and a highlight layer each get their own).
    private class GlowLayer
    {
        public int layer;
        public bool soft;
        public GameObject go;
        public SpriteRenderer sr;
        public Texture2D tex;
        public Sprite sprite;
    }

    // All the hazard tiles of ONE Tilemap that are one kind (lava or water), and the glow made for them.
    private class Pool
    {
        public Tilemap map;
        public int kind;
        public Vector2 cellSize;
        public Vector2 artOffset;   // how far the tile art is drawn from the middle of its grid cell
        public float phase;
        public readonly float[] seedX = new float[GlowLayers];
        public readonly float[] seedY = new float[GlowLayers];
        public readonly List<Vector3Int> cells = new List<Vector3Int>();
        public readonly HashSet<Vector3Int> set = new HashSet<Vector3Int>(CellComparer.Instance);
        public readonly List<Vector3Int> visible = new List<Vector3Int>();
        public readonly List<GlowLayer> glow = new List<GlowLayer>();                                           // every layer of every block, for the per-frame update
        public readonly Dictionary<Vector2Int, GlowBlock> blocks = new Dictionary<Vector2Int, GlowBlock>();   // the same layers, by block
    }

    // One baked block of a pool: its layers, and a fingerprint of what it was baked from (so an unchanged block is not baked again).
    private class GlowBlock
    {
        public ulong hash;
        public int gen;   // the last rebuild that confirmed this block is still wanted
        public readonly List<GlowLayer> layers = new List<GlowLayer>();
    }

    // One block waiting to be baked.
    private struct BakeJob
    {
        public Pool pool;
        public int bx, by;
        public float distance;   // squared distance to the camera: the nearest are baked first
    }

    // Unity's own hash of a Vector3Int is x ^ (y << 4) ^ ..., which makes a great many cells of a grid collide, so a big pool of tiles got
    // slower to look up the bigger it was. This one spreads them out.
    private sealed class CellComparer : IEqualityComparer<Vector3Int>
    {
        public static readonly CellComparer Instance = new CellComparer();

        public bool Equals(Vector3Int a, Vector3Int b)
        {
            return a.x == b.x && a.y == b.y && a.z == b.z;
        }

        public int GetHashCode(Vector3Int v)
        {
            unchecked
            {
                return (v.x * 73856093) ^ (v.y * 19349663) ^ (v.z * 83492791);
            }
        }
    }

    // One piece hopping out of a tile.
    private class Hop
    {
        public Transform t;
        public SpriteRenderer sr;
        public Vector2 from, to;
        public float height, life, age, size;
        public Color colour;
        public bool active;
    }

    // What one player was doing last frame.
    private class Walker
    {
        public bool has;
        public Vector2 last;
        public int kind = None;
        public float distance;
        public float lastStepTime = -10f;
        public Tilemap doubtMap;   // an automatically found "wall" this player is standing in...
        public float doubt;        // ...and for how long
    }

    // One sprite's pixels (cached, so a tile that is picked a hundred times is only read once).
    private class RawSprite
    {
        public Color[] pixels;
        public int w, h;
        public int[] solid;   // indexes of the pixels that are solid enough to take a colour from
    }

    private static readonly Dictionary<Sprite, RawSprite> pixelCache = new Dictionary<Sprite, RawSprite>();
    private static Sprite square;

    // Static values survive between Play sessions when "Reload Domain" is switched off, so they are reset by hand.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        pixelCache.Clear();
        square = null;
    }

    private readonly List<Pool> pools = new List<Pool>();
    private readonly List<Tilemap> wallMaps = new List<Tilemap>();
    private readonly HashSet<Tilemap> notWalls = new HashSet<Tilemap>();
    private readonly Dictionary<TileBase, int> tileKinds = new Dictionary<TileBase, int>();
    private readonly Dictionary<Sprite, int> spriteKinds = new Dictionary<Sprite, int>();
    private readonly Collider2D[] wallBuffer = new Collider2D[1];
    private readonly float[] ambientTimer = new float[KindCount];
    private readonly Walker[] walkers = new Walker[MaxPlayers + 1];

    private ContactFilter2D wallFilter;
    private FloorManager floorManager;
    private Tilemap[] allMaps = new Tilemap[0];
    private GameObject root;
    private Hop[] hops;
    private int activeHops;
    private AudioSource[] sources;
    private int nextSource;

    private Material additiveMaterial;
    private Material softMaterial;
    private Material plainMaterial;
    private bool materialsTried;
    private bool shaderOk;
    private bool autoWalls;
    private string lastLog;

    private string lavaName = "lava";
    private string waterName = "water";
    private bool dirty = true;
    private bool built;
    private long signature;
    private float nextRescan;
    private float lastBuild = -10f;
    private float nextVisible;
    private float clock;        // the glow's own clock: it stops while the game is held
    private bool wasHeld;
    private bool warnedSorting;

    private int glowLayerId, glowOrder, pieceLayerId, pieceOrder;

    // Glow baking: a queue of blocks, of which a few milliseconds are baked each frame.
    private readonly List<BakeJob> bakeQueue = new List<BakeJob>();
    private readonly HashSet<Vector2Int> blockSet = new HashSet<Vector2Int>();
    private readonly List<Vector2Int> staleKeys = new List<Vector2Int>();
    private readonly HashSet<Tilemap> hazardMaps = new HashSet<Tilemap>();   // the Tilemaps lava / water is looked for in
    private int bakeNext;
    private int generation;
    private bool bakePending;
    private bool purgeGlow;

    // The baker's working memory, kept between blocks so that baking makes next to no garbage.
    private bool[] bufInPool, bufNear, bufFoot, bufOpenCell;
    private float[] bufAlpha, bufOpenTex, bufDist, bufWeight, bufTemp;
    private byte[] bufValue;

    // ------------------------------------------------------------ lifecycle

    private void Awake()
    {
        for (int i = 0; i < walkers.Length; i++) walkers[i] = new Walker();
        for (int k = 0; k < KindCount; k++) ambientTimer[k] = Random.Range(0.3f, 1.5f);
    }

    private void OnEnable()
    {
        FloorController.FloorChanged += OnFloorChanged;
        Tilemap.tilemapTileChanged += OnTilesChanged;
    }

    private void OnDisable()
    {
        FloorController.FloorChanged -= OnFloorChanged;
        Tilemap.tilemapTileChanged -= OnTilesChanged;

        // Switched off (for example by PauseManager's World Scripts): hold still. The next Update lets everything carry on.
        SetHeld(true);
    }

    private void OnDestroy()
    {
        DestroyPools();
        if (additiveMaterial != null) Destroy(additiveMaterial);
        if (softMaterial != null) Destroy(softMaterial);
        if (plainMaterial != null) Destroy(plainMaterial);
        if (root != null) Destroy(root);
    }

    private void OnFloorChanged(int floor)
    {
        // The players are teleported and a different set of tiles may be on show. Nothing of the old glow is worth keeping,
        // and this rebuild must not wait for the spacing between rebuilds.
        dirty = true;
        purgeGlow = true;
        lastBuild = -10f;
        ClearHops();
        for (int i = 0; i < walkers.Length; i++) walkers[i].has = false;
    }

    // Only a change that can change which tiles are lava / water, or where the light may go, causes a rebuild. A Tilemap that other
    // scripts repaint, tint or animate all the time (this event then fires over and over) must not make every tile be re-read and every
    // glow be baked again each time.
    private void OnTilesChanged(Tilemap map, Tilemap.SyncTile[] tiles)
    {
        if (dirty) return;   // a rebuild is already waiting

        // Nothing built yet, a whole room at once (a new floor), or a Tilemap this script has not seen: just rebuild.
        if (!built || tiles == null || tiles.Length > 48 || !IsKnownMap(map))
        {
            dirty = true;
            return;
        }

        bool hazardMap = hazardMaps.Contains(map);
        bool wallMap = wallMaps.Contains(map);

        for (int i = 0; i < tiles.Length; i++)
        {
            Vector3Int cell = tiles[i].position;
            if (cell.z != 0) continue;   // only Z 0 counts, like FloorManager

            TileBase tile = tiles[i].tile;
            int before = hazardMap ? KindAt(map, cell) : None;

            if (hazardMap)
            {
                // Did this cell become lava / water, stop being it, or turn from one into the other?
                int now = tile == null ? None : KindOfTile(tile, map, cell);
                if (now != before)
                {
                    dirty = true;
                    return;
                }
            }

            // Still the same lava / water tile (animated or tinted by a script, say): nothing around it changes.
            if (before != None) continue;

            // A wall changing next to a pool, or a floor tile being taken away there (when the light only goes over floor), changes
            // where the light may go. A floor tile that is added, or swapped for another, is not looked at here: the periodic check of
            // the tile counts finds an added one, and a swapped one changes nothing.
            if ((wallMap || (glowOnlyOverTiles && tile == null)) && NearAnyPool(map, cell))
            {
                dirty = true;
                return;
            }
        }
    }

    private bool IsKnownMap(Tilemap map)
    {
        return map != null && System.Array.IndexOf(allMaps, map) >= 0;
    }

    // ------------------------------------------------------------ the frame

    private void Update()
    {
        if (!effectsEnabled)
        {
            if (root != null && root.activeSelf)
            {
                ClearHops();
                root.SetActive(false);
            }
            return;
        }

        EnsureRoot();
        if (!root.activeSelf) root.SetActive(true);

        // Paused by PauseManager, the stairs menu or the notebook: hold everything exactly where it is.
        bool held = WorldHeld();
        SetHeld(held);
        if (held) return;

        float dt = Time.deltaTime;
        clock += dt;

        if (!built || Time.time >= nextRescan || (dirty && Time.time - lastBuild >= minRebuildSeconds)) Rescan();
        if (Time.time >= nextVisible)
        {
            nextVisible = Time.time + 0.4f;
            RefreshVisible();
        }

        ProcessBake();
        UpdateGlow();

        if (!particlesEnabled && activeHops > 0) ClearHops();

        // Splashes first: a problem while reading the players must not stop them.
        if (particlesEnabled) TickAmbient(dt);
        UpdateHops(dt);
        TrackPlayers(dt);
    }

    // True while the world should hold still. PauseManager.IsFrozen is only true for an OFFLINE pause: online, the world runs on
    // behind the menu, so the lava does too.
    private static bool WorldHeld()
    {
        return PauseManager.IsFrozen || FoeController.IsPaused || MenuController.IsOpen || Time.timeScale <= 0.0001f;
    }

    private void SetHeld(bool held)
    {
        if (held == wasHeld) return;
        wasHeld = held;
        if (sources == null) return;

        for (int i = 0; i < sources.Length; i++)
        {
            AudioSource s = sources[i];
            if (s == null || !s.isActiveAndEnabled) continue;
            if (held) { if (s.isPlaying) s.Pause(); }
            else s.UnPause();
        }
    }

    private void EnsureRoot()
    {
        if (root != null) return;
        // Its own object at the origin (not under this one), so the scale of whatever this script sits on can't distort anything.
        root = new GameObject("HazardTileFx (effects)");
    }

    // ------------------------------------------------------------ reading the tiles

    private void Rescan()
    {
        // A change is waiting, but the last rebuild was a moment ago: not yet.
        if (built && dirty && Time.time - lastBuild < minRebuildSeconds) return;

        nextRescan = Time.time + rescanSeconds;

        Tilemap[] all = FindObjectsByType<Tilemap>(FindObjectsSortMode.None);
        long sig = Signature(all);
        if (built && !dirty && sig == signature)
        {
            RefreshSorting();   // nothing changed in the tiles, but a player may have spawned since
            ApplySorting();
            return;
        }

        signature = sig;
        dirty = false;
        built = true;
        lastBuild = Time.time;
        Rebuild(all);
    }

    // A number that changes when a Tilemap is shown / hidden, gets or loses tiles, or its size changes. Added up (not chained), so the
    // order FindObjectsByType returns the maps in doesn't matter.
    private static long Signature(Tilemap[] maps)
    {
        unchecked
        {
            long sig = 17;
            for (int i = 0; i < maps.Length; i++)
            {
                Tilemap m = maps[i];
                if (m == null || !m.gameObject.activeInHierarchy) continue;

                BoundsInt b = m.cellBounds;
                // Which Tilemap this is. Not GetInstanceID(): newer Unity versions made it an error (EntityId replaced it), and
                // this identity hash works the same in every version.
                long h = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m);
                h = h * 31 + m.GetUsedTilesCount();
                h = h * 31 + b.xMin;
                h = h * 31 + b.yMin;
                h = h * 31 + b.size.x;
                h = h * 31 + b.size.y;
                h = h * 31 + (HasSolidCollider(m) ? 1 : 0);
                sig += h * 2654435761L;
            }
            return sig;
        }
    }

    private void Rebuild(Tilemap[] all)
    {
        EnsureRoot();

        // A new floor (or "Rebuild Now"): start from nothing. Otherwise the pools, and the glow baked for them, are kept, so that only
        // the blocks whose tiles really changed are baked again.
        if (purgeGlow)
        {
            purgeGlow = false;
            DestroyPools();
        }

        tileKinds.Clear();
        spriteKinds.Clear();
        allMaps = all;

        for (int i = 0; i < pools.Count; i++)
        {
            pools[i].cells.Clear();
            pools[i].set.Clear();
            pools[i].visible.Clear();
        }

        if (floorManager == null) floorManager = FindAnyObjectByType<FloorManager>();
        lavaName = floorManager != null ? floorManager.LavaName : fallbackLavaName;
        waterName = floorManager != null ? floorManager.WaterName : fallbackWaterName;

        // The same Tilemaps FloorManager reads its hazards from. Without a FloorManager: every Tilemap.
        Tilemap[] candidates = floorManager != null ? floorManager.HazardTilemapList : all;
        hazardMaps.Clear();
        if (candidates != null)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                Tilemap map = candidates[i];
                if (map == null || !map.gameObject.activeInHierarchy) continue;
                hazardMaps.Add(map);
                ScanMap(map);
            }
        }

        // A pool with no lava / water left takes its glow with it.
        for (int i = pools.Count - 1; i >= 0; i--)
        {
            if (pools[i].map != null && pools[i].cells.Count > 0) continue;
            DestroyPoolGlow(pools[i]);
            pools.RemoveAt(i);
        }

        FindWalls(all);
        BuildMaterials();   // looks the shader up now so the setup line can say what it found

        RefreshSorting();
        QueueBake();        // the glow itself is baked over the next frames, see ProcessBake
        ApplySorting();
        RefreshVisible();
    }

    // Finds every lava and water tile of one Tilemap.
    private void ScanMap(Tilemap map)
    {
        BoundsInt b = map.cellBounds;
        b.zMin = 0;   // like FloorManager: only tiles at Z 0 count
        b.zMax = 1;
        if (b.size.x <= 0 || b.size.y <= 0) return;

        TileBase[] tiles = map.GetTilesBlock(b);
        Pool[] made = new Pool[KindCount];

        int i = 0;
        for (int y = b.yMin; y < b.yMax; y++)
        {
            for (int x = b.xMin; x < b.xMax; x++, i++)
            {
                if (i >= tiles.Length) return;
                TileBase tile = tiles[i];
                if (tile == null) continue;

                Vector3Int cell = new Vector3Int(x, y, 0);
                int kind = KindOfTile(tile, map, cell);
                if (kind == None) continue;

                if (made[kind] == null)
                {
                    // The pool of the last rebuild is reused (with its phase, its noise seeds and its baked glow): the glow keeps its
                    // look from one rebuild to the next, and an unchanged block does not have to be baked again.
                    Vector2 size = CellWorldSize(map);
                    Pool pool = FindPool(map, kind);
                    if (pool == null)
                    {
                        pool = new Pool { map = map, kind = kind, phase = Random.value * 6.2832f };
                        for (int l = 0; l < GlowLayers; l++)
                        {
                            pool.seedX[l] = Random.Range(0f, 200f);
                            pool.seedY[l] = Random.Range(0f, 200f);
                        }
                        pools.Add(pool);
                    }
                    pool.cellSize = size;
                    pool.artOffset = ArtOffset(map, cell, size);
                    made[kind] = pool;
                }
                made[kind].cells.Add(cell);
                made[kind].set.Add(cell);
            }
        }
    }

    // Lava or water? Same rule as FloorManager: the name of the tile asset OR of its sprite.
    private int KindOfTile(TileBase tile, Tilemap map, Vector3Int cell)
    {
        int kind;
        if (!tileKinds.TryGetValue(tile, out kind))
        {
            kind = KindOfName(tile.name);
            if (kind == None)
            {
                // A plain Tile always shows the same sprite, so its sprite is looked at once for the whole asset, not once per cell
                // (a floor of thousands of ordinary tiles used to cost a native call per tile on every rebuild). Other kinds of tile
                // (rule tiles, animated tiles) can show different sprites, so those are still looked at cell by cell.
                if (tile.GetType() == typeof(UnityEngine.Tilemaps.Tile))
                {
                    Sprite own = ((UnityEngine.Tilemaps.Tile)tile).sprite;
                    kind = own != null ? KindOfName(own.name) : None;
                }
                else
                {
                    kind = Dynamic;
                }
            }
            tileKinds[tile] = kind;
        }
        if (kind != Dynamic) return kind;

        Sprite sprite = map.GetSprite(cell);
        if (sprite == null) return None;

        if (!spriteKinds.TryGetValue(sprite, out kind))
        {
            kind = KindOfName(sprite.name);
            spriteKinds[sprite] = kind;
        }
        return kind;
    }

    private int KindOfName(string candidate)
    {
        if (FloorManager.TileNameHas(candidate, lavaName)) return Lava;
        if (FloorManager.TileNameHas(candidate, waterName)) return Water;
        return None;
    }

    private static Vector2 CellWorldSize(Tilemap map)
    {
        Vector3 a = map.GetCellCenterWorld(Vector3Int.zero);
        Vector3 bx = map.GetCellCenterWorld(Vector3Int.right);
        Vector3 by = map.GetCellCenterWorld(Vector3Int.up);
        float w = Mathf.Abs(bx.x - a.x);
        float h = Mathf.Abs(by.y - a.y);
        return new Vector2(w > 0.0001f ? w : 1f, h > 0.0001f ? h : 1f);
    }

    // How far the tile ART is drawn from the middle of its grid cell. A Tilemap draws a sprite with its pivot on the map's Tile Anchor
    // (the middle of the cell by default), so a sprite whose pivot is a corner, or a map whose anchor is not the middle, shows the tile
    // shifted off the grid. (0, 0) for the usual centred sprite. The glow is moved by this so it lands on the art and not on the grid.
    private static Vector2 ArtOffset(Tilemap map, Vector3Int cell, Vector2 cellSize)
    {
        Sprite sprite = map.GetSprite(cell);
        if (sprite == null) return Vector2.zero;

        Vector3 scale = map.transform.lossyScale;
        Vector3 anchor = map.tileAnchor;
        Rect rect = sprite.rect;
        float ppu = Mathf.Max(0.0001f, sprite.pixelsPerUnit);

        float x = (anchor.x - 0.5f) * cellSize.x + ((rect.width * 0.5f - sprite.pivot.x) / ppu) * scale.x;
        float y = (anchor.y - 0.5f) * cellSize.y + ((rect.height * 0.5f - sprite.pivot.y) / ppu) * scale.y;

        Vector2 offset = new Vector2(x, y);
        return offset.magnitude > 0.02f ? offset : Vector2.zero;
    }

    private bool IsPoolMap(Tilemap map)
    {
        for (int i = 0; i < pools.Count; i++)
        {
            if (pools[i].map == map) return true;
        }
        return false;
    }

    private Pool FindPool(Tilemap map, int kind)
    {
        for (int i = 0; i < pools.Count; i++)
        {
            if (pools[i].map == map && pools[i].kind == kind) return pools[i];
        }
        return null;
    }

    // Lava, water or None, as of the last rebuild, for one cell of one Tilemap.
    private int KindAt(Tilemap map, Vector3Int cell)
    {
        for (int i = 0; i < pools.Count; i++)
        {
            if (pools[i].map == map && pools[i].set.Contains(cell)) return pools[i].kind;
        }
        return None;
    }

    // Is this cell of this Tilemap close enough to a lava / water tile that changing it can change the glow?
    private bool NearAnyPool(Tilemap map, Vector3Int cell)
    {
        if (pools.Count == 0) return false;

        int range = (glowBleed > 0.05f ? Mathf.CeilToInt(glowBleed) : 0) + Mathf.CeilToInt(glowEdgeSoftness * 2f) + 2;
        Vector3 world = map.GetCellCenterWorld(cell);

        for (int i = 0; i < pools.Count; i++)
        {
            Pool pool = pools[i];
            if (pool.map == null) continue;

            Vector3Int c = pool.map.WorldToCell(world);
            for (int dy = -range; dy <= range; dy++)
            {
                for (int dx = -range; dx <= range; dx++)
                {
                    if (pool.set.Contains(new Vector3Int(c.x + dx, c.y + dy, 0))) return true;
                }
            }
        }
        return false;
    }

    // True if any Tilemap has a tile on this point (there is floor, or something, to light).
    private bool HasAnyTile(Vector2 p)
    {
        for (int i = 0; i < allMaps.Length; i++)
        {
            Tilemap m = allMaps[i];
            if (m == null || !m.gameObject.activeInHierarchy) continue;

            Vector3Int c = m.WorldToCell(p);
            c.z = 0;
            if (m.HasTile(c)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------ walls

    private void FindWalls(Tilemap[] all)
    {
        wallMaps.Clear();

        if (wallTilemaps != null && wallTilemaps.Length > 0)
        {
            autoWalls = false;
            for (int i = 0; i < wallTilemaps.Length; i++)
            {
                if (wallTilemaps[i] != null) wallMaps.Add(wallTilemaps[i]);
            }
        }
        else
        {
            autoWalls = true;
            for (int i = 0; i < all.Length; i++)
            {
                Tilemap m = all[i];
                if (m == null || !m.gameObject.activeInHierarchy || IsPoolMap(m) || notWalls.Contains(m)) continue;
                if (HasSolidCollider(m)) wallMaps.Add(m);
            }
        }

        wallFilter = new ContactFilter2D();
        wallFilter.SetLayerMask(wallMask);
        wallFilter.useTriggers = false;
    }

    private static bool HasSolidCollider(Tilemap map)
    {
        TilemapCollider2D tc = map.GetComponent<TilemapCollider2D>();
        if (tc != null && tc.enabled && !tc.isTrigger) return true;

        CompositeCollider2D cc = map.GetComponent<CompositeCollider2D>();
        return cc != null && cc.enabled && !cc.isTrigger;
    }

    private bool HasWalls
    {
        get { return wallMaps.Count > 0 || wallMask.value != 0; }
    }

    // The wall Tilemap that has a tile on this exact point, or null.
    private Tilemap WallMapAt(Vector2 p)
    {
        for (int i = 0; i < wallMaps.Count; i++)
        {
            Tilemap m = wallMaps[i];
            if (m == null) continue;

            Vector3Int c = m.WorldToCell(p);
            c.z = 0;   // a Tilemap at a different Z would otherwise look one layer off and find nothing
            if (m.HasTile(c)) return m;
        }
        return null;
    }

    // True if this exact point is inside a wall.
    private bool IsWallAt(Vector2 p)
    {
        if (WallMapAt(p) != null) return true;
        if (wallMask.value != 0 && Physics2D.OverlapPoint(p, wallFilter, wallBuffer) > 0) return true;
        return false;
    }

    // Inside a wall, or closer to one than "Wall Padding".
    private bool IsNearWall(Vector2 p)
    {
        if (IsWallAt(p)) return true;
        if (wallPadding <= 0f) return false;

        return IsWallAt(p + new Vector2(wallPadding, 0f)) ||
               IsWallAt(p - new Vector2(wallPadding, 0f)) ||
               IsWallAt(p + new Vector2(0f, wallPadding)) ||
               IsWallAt(p - new Vector2(0f, wallPadding));
    }

    // A player is standing on lava or water that an AUTOMATICALLY found wall says is a wall tile. Nobody can stand in a wall, so if it
    // goes on for half a second that Tilemap is not a wall (a ground layer with a collider, say) and is dropped.
    private void CheckWallDoubt(Walker w, Vector2 feet, float dt)
    {
        Tilemap claimed = autoWalls ? WallMapAt(feet) : null;
        if (claimed == null)
        {
            w.doubtMap = null;
            w.doubt = 0f;
            return;
        }

        if (claimed != w.doubtMap)
        {
            w.doubtMap = claimed;
            w.doubt = 0f;
        }

        w.doubt += dt;
        if (w.doubt < WallDoubtSeconds) return;

        notWalls.Add(claimed);
        wallMaps.Remove(claimed);
        w.doubtMap = null;
        w.doubt = 0f;
        dirty = true;   // bake the glow again, now that tile is not a wall
        Debug.LogWarning("HazardTileFx: the Tilemap '" + claimed.name + "' has a solid collider, so it was taken for a wall, but a player is standing on lava / water " +
                         "in it. It is not treated as a wall any more. If it should be, set the walls yourself in 'Wall Tilemaps'.", claimed);
    }

    // ------------------------------------------------------------ layers

    // Works out where the effects sit: the players' sorting layer, a little above the highest player, but below any wall
    // that is drawn in front of the players.
    private void RefreshSorting()
    {
        bool foundPlayer = false;
        int layer = 0;
        int top = 0;
        for (int n = 1; n <= MaxPlayers; n++)
        {
            CoopHealth p = CoopHealth.Get(n);
            if (p == null) continue;

            SpriteRenderer r = p.GetComponentInChildren<SpriteRenderer>();
            if (r == null) continue;

            if (!foundPlayer)
            {
                layer = r.sortingLayerID;
                top = r.sortingOrder;
                foundPlayer = true;
            }
            else if (r.sortingLayerID == layer)
            {
                top = Mathf.Max(top, r.sortingOrder);
            }
        }

        int tileLayer = 0;
        int tileOrder = 0;
        if (pools.Count > 0 && pools[0].map != null)
        {
            TilemapRenderer tr = pools[0].map.GetComponent<TilemapRenderer>();
            if (tr != null)
            {
                tileLayer = tr.sortingLayerID;
                tileOrder = tr.sortingOrder;
            }
        }

        int fxLayer = foundPlayer ? layer : tileLayer;
        int above = foundPlayer ? top : tileOrder;
        int fxOrder = above + sortingOrdersAbovePlayers;

        // A wall drawn in front of the players on the same layer: stay one order below its lowest tile.
        int ceiling = int.MaxValue;
        for (int i = 0; i < wallMaps.Count; i++)
        {
            Tilemap m = wallMaps[i];
            if (m == null) continue;

            TilemapRenderer wr = m.GetComponent<TilemapRenderer>();
            if (wr == null || wr.sortingLayerID != fxLayer || wr.sortingOrder <= above) continue;
            ceiling = Mathf.Min(ceiling, wr.sortingOrder);
        }

        if (ceiling != int.MaxValue && fxOrder >= ceiling)
        {
            fxOrder = ceiling - 1;
            if (fxOrder <= above && !warnedSorting)
            {
                warnedSorting = true;
                Debug.LogWarning("HazardTileFx: a wall is drawn right in front of the players (sorting order " + ceiling + " against " + above +
                                 "), so there is no room for the effects between them. They are drawn behind the players for now. " +
                                 "Leave a gap of 3 or more sorting orders between the players and the walls to get them in front.", this);
            }
        }

        pieceLayerId = fxLayer;
        pieceOrder = fxOrder;

        if (glowOverCharacters)
        {
            glowLayerId = fxLayer;
            glowOrder = (fxOrder - 1 > above) ? fxOrder - 1 : fxOrder;   // one order under the pieces when there is room, still in front of the players
        }
        else
        {
            glowLayerId = tileLayer;
            glowOrder = tileOrder + 1;   // sits on the tiles, behind the characters
        }
    }

    private void ApplySorting()
    {
        for (int i = 0; i < pools.Count; i++)
        {
            List<GlowLayer> glow = pools[i].glow;
            for (int g = 0; g < glow.Count; g++)
            {
                if (glow[g].sr == null) continue;
                glow[g].sr.sortingLayerID = glowLayerId;
                glow[g].sr.sortingOrder = glowOrder;   // all layers share one order: they are blended together, so which is on top doesn't matter
            }
        }

        if (hops == null) return;
        for (int i = 0; i < hops.Length; i++)
        {
            hops[i].sr.sortingLayerID = pieceLayerId;
            hops[i].sr.sortingOrder = pieceOrder;
        }
    }

    // ------------------------------------------------------------ the glow: materials

    // Makes the glow materials from the shader. Nothing to create or assign in the project: they only exist while the game runs.
    // Two kinds: additive (adds light) and soft light (tints and brightens what is underneath). Without the shader a plain sprite is used,
    // which can only paint over, so it is made weaker.
    private void BuildMaterials()
    {
        if (materialsTried) return;
        materialsTried = true;

        Shader shader = null;
        if (shaderGlow) shader = glowShader != null ? glowShader : Shader.Find(GlowShaderName);
        if (shader != null && shader.isSupported)
        {
            additiveMaterial = MakeGlowMaterial(shader, false);
            softMaterial = MakeGlowMaterial(shader, true);
            shaderOk = true;

            if (!additiveMaterial.HasProperty("_SrcBlend"))
            {
                Debug.LogWarning("HazardTileFx: the glow shader is the OLD version of HazardGlow.shader (it has no soft light). " +
                                 "Replace the file with the new one.", this);
            }
            return;
        }

        // No glow shader. In URP's 2D renderer the default sprite material is LIT (a dark scene would swallow the glow), so ask for the unlit one.
        Shader unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (unlit != null && unlit.isSupported) plainMaterial = new Material(unlit);
    }

    private static Material MakeGlowMaterial(Shader shader, bool soft)
    {
        Material m = new Material(shader);
        m.name = soft ? "HazardGlow (soft light)" : "HazardGlow (additive)";
        m.SetFloat("_Mode", soft ? 1f : 0f);

        // Additive: source + destination. Soft light: 2 x source x destination, where a source of 50% grey changes nothing.
        m.SetFloat("_SrcBlend", soft ? (float)UnityEngine.Rendering.BlendMode.DstColor : (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlend", soft ? (float)UnityEngine.Rendering.BlendMode.SrcColor : (float)UnityEngine.Rendering.BlendMode.One);
        return m;
    }

    private Material MaterialFor(bool soft)
    {
        if (shaderOk) return soft ? softMaterial : additiveMaterial;
        return plainMaterial;
    }

    // Which of the two layers is drawn as soft light in the chosen mode.
    private bool LayerIsSoft(int layer)
    {
        switch (glowMode)
        {
            case GlowMode.SoftLight: return true;
            case GlowMode.SoftLightAndAdditive: return layer == 0;
            default: return false;
        }
    }

    // ------------------------------------------------------------ the glow: baking

    // The glow is baked in blocks of 16 x 16 tiles. Only blocks that have lava / water in them, or that the light can reach, get a texture,
    // so a map with two lakes far apart doesn't pay for the space between them. Baking is the expensive part of this script, so:
    //   * a rebuild only QUEUES the blocks. Each frame a few milliseconds of the queue are baked (ProcessBake), nearest the camera first;
    //   * a block remembers a fingerprint of what it was baked from. If a rebuild finds the same fingerprint, the block is left alone;
    //   * the old glow of a block stays on show until the new one is ready.
    private void QueueBake()
    {
        generation++;
        bakeQueue.Clear();
        bakeNext = 0;
        bakePending = true;

        bool bleeding = glowBleed > 0.05f;
        int reach = bleeding ? Mathf.CeilToInt(glowBleed) : 0;

        Camera cam = Camera.main;
        Vector2 eye = cam != null ? (Vector2)cam.transform.position : Vector2.zero;

        for (int p = 0; p < pools.Count; p++)
        {
            Pool pool = pools[p];
            if (pool.map == null || pool.cells.Count == 0) continue;

            blockSet.Clear();
            int lastX0 = int.MinValue, lastX1 = 0, lastY0 = 0, lastY1 = 0;
            for (int i = 0; i < pool.cells.Count; i++)
            {
                Vector3Int c = pool.cells[i];
                int bx0 = FloorDiv(c.x - reach, BlockTiles), bx1 = FloorDiv(c.x + reach, BlockTiles);
                int by0 = FloorDiv(c.y - reach, BlockTiles), by1 = FloorDiv(c.y + reach, BlockTiles);
                if (bx0 == lastX0 && bx1 == lastX1 && by0 == lastY0 && by1 == lastY1) continue;   // the same blocks as the cell before
                lastX0 = bx0;
                lastX1 = bx1;
                lastY0 = by0;
                lastY1 = by1;

                for (int by = by0; by <= by1; by++)
                {
                    for (int bx = bx0; bx <= bx1; bx++) blockSet.Add(new Vector2Int(bx, by));
                }
            }

            foreach (Vector2Int block in blockSet)
            {
                Vector3 middle = pool.map.GetCellCenterWorld(new Vector3Int(block.x * BlockTiles + BlockTiles / 2, block.y * BlockTiles + BlockTiles / 2, 0));
                float dx = middle.x - eye.x;
                float dy = middle.y - eye.y;
                bakeQueue.Add(new BakeJob { pool = pool, bx = block.x, by = block.y, distance = dx * dx + dy * dy });
            }
        }

        bakeQueue.Sort((a, b) => a.distance.CompareTo(b.distance));
        if (bakeQueue.Count == 0) FinishBake();
    }

    // Bakes queued blocks until this frame's share of time is used up. At least one block is always baked, so the queue always moves on.
    private void ProcessBake()
    {
        if (!bakePending) return;

        // Behind a black screen nobody sees the glow come in, so there is time to spend.
        float budget = FloorController.BlocksInput ? Mathf.Max(bakeBudgetMs, 16f) : bakeBudgetMs;
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();

        while (bakeNext < bakeQueue.Count)
        {
            BakeJob job = bakeQueue[bakeNext++];
            if (job.pool != null && job.pool.map != null) BakeBlock(job.pool, job.bx, job.by);
            if (watch.Elapsed.TotalMilliseconds >= budget) break;
        }

        if (bakeNext >= bakeQueue.Count) FinishBake();
    }

    private void FinishBake()
    {
        bakePending = false;
        bakeQueue.Clear();
        bakeNext = 0;

        for (int p = 0; p < pools.Count; p++)
        {
            Pool pool = pools[p];

            // A block that this rebuild did not confirm has lost its lava / water: take it away.
            staleKeys.Clear();
            foreach (KeyValuePair<Vector2Int, GlowBlock> pair in pool.blocks)
            {
                if (pair.Value.gen != generation) staleKeys.Add(pair.Key);
            }
            for (int i = 0; i < staleKeys.Count; i++) RemoveBlock(pool, staleKeys[i]);

            if (pool.map != null && pool.glow.Count == 0 && pool.cells.Count > 0)
            {
                Debug.LogWarning("HazardTileFx: no glow could be made for the " + pool.cells.Count + " " + (pool.kind == Lava ? "lava" : "water") +
                                 " tile(s) of the Tilemap '" + pool.map.name + "'. Almost certainly every one of them lies under a wall Tilemap (walls found: " +
                                 WallNames() + "). If that is wrong, set 'Wall Tilemaps' by hand.", this);
            }
        }

        LogSetup();
    }

    private static int FloorDiv(int a, int b)
    {
        return Mathf.FloorToInt((float)a / b);
    }

    // A buffer that is reused as long as it is big enough.
    private static T[] Fit<T>(T[] array, int size)
    {
        return (array != null && array.Length >= size) ? array : new T[size];
    }

    private static ulong Mix(ulong hash, int value)
    {
        unchecked
        {
            return (hash ^ (uint)value) * 1099511628211UL;
        }
    }

    private static int Milli(float value)
    {
        return Mathf.RoundToInt(value * 1000f);
    }

    private void BakeBlock(Pool pool, int blockX, int blockY)
    {
        Tilemap map = pool.map;
        Vector2Int key = new Vector2Int(blockX, blockY);

        bool bleeding = glowBleed > 0.05f;
        int reach = bleeding ? Mathf.CeilToInt(glowBleed) : 0;
        int pad = Mathf.CeilToInt(Mathf.Max(glowBleed, glowEdgeSoftness * 2f)) + 1;   // margin of tiles around a block that the light of its neighbours comes from
        int k = Mathf.Clamp(glowTexelsPerTile, 2, 16);
        int cw = BlockTiles + 2 * pad;     // the working grid, in tiles: the block plus a margin all round
        int cellCount = cw * cw;
        int gx0 = blockX * BlockTiles - pad;
        int gy0 = blockY * BlockTiles - pad;

        bufInPool = Fit(bufInPool, cellCount);
        bufNear = Fit(bufNear, cellCount);
        bufFoot = Fit(bufFoot, cellCount);
        bufOpenCell = Fit(bufOpenCell, cellCount);

        // 1. Which tiles of the working grid are lava / water of this pool?
        bool anyPool = false;
        for (int cy = 0; cy < cw; cy++)
        {
            for (int cx = 0; cx < cw; cx++)
            {
                bool inPool = pool.set.Contains(new Vector3Int(gx0 + cx, gy0 + cy, 0));
                bufInPool[cy * cw + cx] = inPool;
                if (inPool) anyPool = true;
            }
        }
        if (!anyPool)
        {
            RemoveBlock(pool, key);
            return;
        }

        // 2. Which tiles are near enough to a pool to matter? Light only reaches "reach" tiles and is smoothed over about twice the edge
        //    softness, so everything further away stays dark whatever is there. Walls and floor are only looked up for the tiles that matter,
        //    not for the whole grid. (bufFoot is borrowed for the first pass.)
        int margin = reach + Mathf.CeilToInt(glowEdgeSoftness * 2f) + 1;
        for (int cy = 0; cy < cw; cy++)
        {
            int row = cy * cw;
            int last = -1000000;
            for (int cx = 0; cx < cw; cx++)
            {
                if (bufInPool[row + cx]) last = cx;
                bufFoot[row + cx] = cx - last <= margin;
            }
            last = 1000000;
            for (int cx = cw - 1; cx >= 0; cx--)
            {
                if (bufInPool[row + cx]) last = cx;
                if (last - cx <= margin) bufFoot[row + cx] = true;
            }
        }
        for (int cx = 0; cx < cw; cx++)
        {
            int last = -1000000;
            for (int cy = 0; cy < cw; cy++)
            {
                if (bufFoot[cy * cw + cx]) last = cy;
                bufNear[cy * cw + cx] = cy - last <= margin;
            }
            last = 1000000;
            for (int cy = cw - 1; cy >= 0; cy--)
            {
                if (bufFoot[cy * cw + cx]) last = cy;
                if (last - cy <= margin) bufNear[cy * cw + cx] = true;
            }
        }

        // 3. Tile by tile: is it lava / water (and not under a wall), and can light get onto it (not a wall, and floor when that is asked for)?
        bool anyFoot = false;
        for (int cy = 0; cy < cw; cy++)
        {
            for (int cx = 0; cx < cw; cx++)
            {
                int index = cy * cw + cx;
                if (!bufNear[index])
                {
                    bufOpenCell[index] = false;
                    bufFoot[index] = false;
                    continue;
                }

                Vector3 centre3 = map.GetCellCenterWorld(new Vector3Int(gx0 + cx, gy0 + cy, 0));
                Vector2 centre = new Vector2(centre3.x, centre3.y);

                bool inPool = bufInPool[index];
                bool lightCanReach = !IsWallAt(centre) && (inPool || !glowOnlyOverTiles || HasAnyTile(centre));

                bufOpenCell[index] = lightCanReach;
                bufFoot[index] = inPool && lightCanReach;
                if (bufFoot[index]) anyFoot = true;
            }
        }
        if (!anyFoot)   // no lava or water anywhere near this block
        {
            RemoveBlock(pool, key);
            return;
        }

        // 4. A fingerprint of everything this block's glow is made from. The same fingerprint as the block already has: nothing to do.
        ulong hash = 14695981039346656037UL;
        unchecked
        {
            for (int i = 0; i < cellCount; i++) hash = (hash ^ (ulong)((bufOpenCell[i] ? 1 : 0) | (bufFoot[i] ? 2 : 0))) * 1099511628211UL;
        }
        hash = Mix(hash, k);
        hash = Mix(hash, pad);
        hash = Mix(hash, glowBands);
        hash = Mix(hash, Milli(glowBleed));
        hash = Mix(hash, Milli(glowEdgeSoftness));
        hash = Mix(hash, Milli(pool.cellSize.x));
        hash = Mix(hash, Milli(pool.cellSize.y));
        hash = Mix(hash, Milli(pool.artOffset.x));
        hash = Mix(hash, Milli(pool.artOffset.y));
        hash = Mix(hash, Milli(glowOffset.x));
        hash = Mix(hash, Milli(glowOffset.y));
        for (int l = 0; l < GlowLayers; l++)
        {
            hash = Mix(hash, Milli(pool.seedX[l]));
            hash = Mix(hash, Milli(pool.seedY[l]));
        }

        GlowBlock existing;
        pool.blocks.TryGetValue(key, out existing);
        if (existing != null && existing.hash == hash)
        {
            existing.gen = generation;
            return;
        }

        // 5. The same, in texels (k per tile).
        int tw = cw * k;
        int n = tw * tw;
        bufAlpha = Fit(bufAlpha, n);
        bufOpenTex = Fit(bufOpenTex, n);
        float[] alpha = bufAlpha;
        float[] open = bufOpenTex;
        float[] dist = null;
        if (bleeding)
        {
            bufDist = Fit(bufDist, n);
            dist = bufDist;
        }

        for (int ty = 0; ty < tw; ty++)
        {
            int rowCell = (ty / k) * cw;
            for (int tx = 0; tx < tw; tx++)
            {
                int ci = rowCell + tx / k;
                int i = ty * tw + tx;
                open[i] = (bleeding ? bufOpenCell[ci] : bufFoot[ci]) ? 1f : 0f;
                if (bleeding)
                {
                    dist[i] = bufFoot[ci] ? 0f : Unreached;
                    alpha[i] = 0f;
                }
                else alpha[i] = bufFoot[ci] ? 1f : 0f;
            }
        }

        if (bleeding)
        {
            // How far the light has to walk from the lava / water to each texel, going around walls, never through them.
            SpreadDistance(dist, open, tw);

            float range = glowBleed * k;
            for (int i = 0; i < n; i++)
            {
                if (open[i] < 0.5f || dist[i] >= range) continue;
                float t = 1f - dist[i] / range;
                alpha[i] = t * t * (3f - 2f * t);   // 1 on the lava / water, easing out to 0 at the end of the bleed
            }

            // Smooth the result. Walls count for nothing in the average, so the light stays full strength right up to a wall and stops there.
            int radius = Mathf.RoundToInt(glowEdgeSoftness * k);
            if (radius >= 1)
            {
                bufWeight = Fit(bufWeight, n);
                bufTemp = Fit(bufTemp, n);
                float[] weight = bufWeight;
                float[] temp = bufTemp;
                System.Array.Copy(open, weight, n);
                BoxBlur(alpha, temp, tw, tw, radius);
                BoxBlur(alpha, temp, tw, tw, radius);
                BoxBlur(weight, temp, tw, tw, radius);
                BoxBlur(weight, temp, tw, tw, radius);
                for (int i = 0; i < n; i++) alpha[i] = (open[i] > 0.5f && weight[i] > 0.0001f) ? Mathf.Clamp01(alpha[i] / weight[i]) : 0f;
            }
        }

        // 6. Cut the middle of the working grid (the block itself) out as a texture, once for each layer.
        bool banded = glowBands >= 2;
        int start = pad * k;
        int rw = BlockTiles * k;
        bufValue = Fit(bufValue, rw * rw);
        Vector3 first = map.GetCellCenterWorld(new Vector3Int(blockX * BlockTiles, blockY * BlockTiles, 0));

        GlowBlock block = new GlowBlock { hash = hash, gen = generation };

        for (int layer = 0; layer < GlowLayers; layer++)
        {
            int minX = rw, minY = rw, maxX = -1, maxY = -1;

            for (int ry = 0; ry < rw; ry++)
            {
                int ty = start + ry;
                float worldY = gy0 + (ty + 0.5f) / k;
                int alphaRow = ty * tw;
                int valueRow = ry * rw;
                for (int rx = 0; rx < rw; rx++)
                {
                    int tx = start + rx;
                    byte value = 0;

                    float a = alpha[alphaRow + tx];
                    if (a > 0.004f)
                    {
                        float worldX = gx0 + (tx + 0.5f) / k;
                        a = Mathf.Clamp01(a * (0.3f + 0.7f * Patches(worldX, worldY, pool.seedX[layer], pool.seedY[layer])));
                        if (banded) a = Mathf.Round(a * glowBands) / glowBands;
                        value = (byte)Mathf.RoundToInt(a * 255f);
                    }

                    bufValue[valueRow + rx] = value;
                    if (value > 0)
                    {
                        if (rx < minX) minX = rx;
                        if (rx > maxX) maxX = rx;
                        if (ry < minY) minY = ry;
                        if (ry > maxY) maxY = ry;
                    }
                }
            }
            if (maxX < 0) continue;   // this layer has no light in this block

            // Only the lit part becomes a texture (with a clear texel around it), so a small puddle is a small quad and not a big
            // see-through rectangle that costs fill rate and memory for nothing.
            int x0 = Mathf.Max(0, minX - 1);
            int y0 = Mathf.Max(0, minY - 1);
            int x1 = Mathf.Min(rw - 1, maxX + 1);
            int y1 = Mathf.Min(rw - 1, maxY + 1);
            int w = x1 - x0 + 1;
            int h = y1 - y0 + 1;

            Color32[] pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int src = (y0 + y) * rw + x0;
                int dst = y * w;
                for (int x = 0; x < w; x++) pixels[dst + x] = new Color32(255, 255, 255, bufValue[src + x]);
            }

            // With mip maps: when the camera is zoomed far out several texels land on one screen pixel, and without them the glow
            // shimmers and sparkles as the camera moves.
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = (bleeding && !banded) ? FilterMode.Trilinear : FilterMode.Point;
            tex.SetPixels32(pixels);
            tex.Apply(true, true);

            // The sprite is w / k units wide (k texels per unit); scaling by the tile size lays it over the tiles.
            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, w, h), Vector2.zero, k, 0, SpriteMeshType.FullRect);

            GameObject go = new GameObject("Glow " + (layer == 0 ? "A" : "B") + (pool.kind == Lava ? " (lava) " : " (water) ") + blockX + "," + blockY);
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3(first.x - pool.cellSize.x * 0.5f + pool.artOffset.x + glowOffset.x + (x0 / (float)k) * pool.cellSize.x,
                                                first.y - pool.cellSize.y * 0.5f + pool.artOffset.y + glowOffset.y + (y0 / (float)k) * pool.cellSize.y,
                                                first.z);
            go.transform.localScale = new Vector3(pool.cellSize.x, pool.cellSize.y, 1f);

            bool soft = LayerIsSoft(layer);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = new Color(1f, 1f, 1f, 0f);
            sr.sortingLayerID = glowLayerId;
            sr.sortingOrder = glowOrder;
            Material material = MaterialFor(soft);
            if (material != null) sr.sharedMaterial = material;

            GlowLayer glowLayer = new GlowLayer { layer = layer, soft = soft, go = go, sr = sr, tex = tex, sprite = sprite };
            block.layers.Add(glowLayer);
            pool.glow.Add(glowLayer);
        }

        // The new block replaces the old one only now that it is ready.
        if (existing != null) DestroyBlock(pool, existing);
        pool.blocks[key] = block;
    }

    private void RemoveBlock(Pool pool, Vector2Int key)
    {
        GlowBlock block;
        if (!pool.blocks.TryGetValue(key, out block)) return;

        DestroyBlock(pool, block);
        pool.blocks.Remove(key);
    }

    private void DestroyBlock(Pool pool, GlowBlock block)
    {
        for (int i = 0; i < block.layers.Count; i++)
        {
            GlowLayer layer = block.layers[i];
            if (layer.go != null) Destroy(layer.go);
            if (layer.sprite != null) Destroy(layer.sprite);
            if (layer.tex != null) Destroy(layer.tex);
            pool.glow.Remove(layer);
        }
        block.layers.Clear();
    }

    // Soft bright and dark patches, about three tiles across with a little finer detail on top. 0..1. Made from world position, so
    // neighbouring blocks match up with no seam.
    private static float Patches(float x, float y, float seedX, float seedY)
    {
        float coarse = Mathf.PerlinNoise(x * 0.3f + seedX, y * 0.3f + seedY);
        float fine = Mathf.PerlinNoise(x * 0.9f + seedX + 31f, y * 0.9f + seedY + 17f);
        return Mathf.Clamp01(Mathf.InverseLerp(0.25f, 0.75f, 0.65f * coarse + 0.35f * fine));
    }

    // Walking distance from the lava / water to every open texel, found by sweeping the grid back and forth. Closed texels (walls)
    // are skipped, so the distance has to go around them.
    private static void SpreadDistance(float[] dist, float[] open, int size)
    {
        const float side = 1f;
        const float diagonal = 1.4142f;

        for (int pass = 0; pass < 4; pass++)
        {
            bool changed = false;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    if (open[i] < 0.5f) continue;

                    float d = dist[i];
                    if (x > 0) d = Mathf.Min(d, dist[i - 1] + side);
                    if (y > 0)
                    {
                        d = Mathf.Min(d, dist[i - size] + side);
                        if (x > 0) d = Mathf.Min(d, dist[i - size - 1] + diagonal);
                        if (x < size - 1) d = Mathf.Min(d, dist[i - size + 1] + diagonal);
                    }
                    if (d < dist[i])
                    {
                        dist[i] = d;
                        changed = true;
                    }
                }
            }

            for (int y = size - 1; y >= 0; y--)
            {
                for (int x = size - 1; x >= 0; x--)
                {
                    int i = y * size + x;
                    if (open[i] < 0.5f) continue;

                    float d = dist[i];
                    if (x < size - 1) d = Mathf.Min(d, dist[i + 1] + side);
                    if (y < size - 1)
                    {
                        d = Mathf.Min(d, dist[i + size] + side);
                        if (x < size - 1) d = Mathf.Min(d, dist[i + size + 1] + diagonal);
                        if (x > 0) d = Mathf.Min(d, dist[i + size - 1] + diagonal);
                    }
                    if (d < dist[i])
                    {
                        dist[i] = d;
                        changed = true;
                    }
                }
            }

            if (!changed) break;
        }
    }

    // A blur that is fast on big grids (a sliding window). Anything outside the grid counts as 0.
    private static void BoxBlur(float[] data, float[] temp, int w, int h, int r)
    {
        float inv = 1f / (2 * r + 1);

        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            float sum = 0f;
            for (int x = 0; x <= r && x < w; x++) sum += data[row + x];
            for (int x = 0; x < w; x++)
            {
                temp[row + x] = sum * inv;
                int add = x + r + 1;
                int remove = x - r;
                if (add < w) sum += data[row + add];
                if (remove >= 0) sum -= data[row + remove];
            }
        }

        for (int x = 0; x < w; x++)
        {
            float sum = 0f;
            for (int y = 0; y <= r && y < h; y++) sum += temp[y * w + x];
            for (int y = 0; y < h; y++)
            {
                data[y * w + x] = sum * inv;
                int add = y + r + 1;
                int remove = y - r;
                if (add < h) sum += temp[add * w + x];
                if (remove >= 0) sum -= temp[remove * w + x];
            }
        }
    }

    // ------------------------------------------------------------ the glow: every frame

    // The two layers breathe out of step with each other: where one fades, the other brightens, so the light seems to drift over the pool.
    private void UpdateGlow()
    {
        float plain = shaderOk ? 1f : 0.55f;   // a plain overlay can only paint over, so it needs to be softer

        for (int i = 0; i < pools.Count; i++)
        {
            Pool pool = pools[i];
            Look look = pool.kind == Lava ? lava : water;
            bool on = glowEnabled && look.enabled && look.glow && look.glowOpacity > 0f && glowOpacityAll > 0f;

            // "Glow Always": nothing breathes. The whole glow sits at its full Opacity, the main layer at its peak and the
            // highlight layer at a fixed middle value, so the light stays on and does not fade in and out.
            bool steady = look.glowAlways;
            float speed = 6.2832f / look.glowPulseSeconds;
            float envelope = steady ? 1f : 1f - look.glowPulse + look.glowPulse * (0.5f + 0.5f * Mathf.Sin(clock * speed + pool.phase));
            float strength = look.glowOpacity * glowOpacityAll * envelope * plain;
            float mainWave = steady ? 1f : 0.5f + 0.5f * Mathf.Sin(clock * speed * 1.3f + pool.phase * 2f);
            float highlightWave = steady ? 0.5f : 0.5f + 0.5f * Mathf.Sin(clock * speed + pool.phase * 2f + 2.4f);

            // "Glow Fades": one clean fade in and out. Both layers follow it, so nothing fills in while the other dims.
            if (glowFades)
            {
                float fade = 0.5f - 0.5f * Mathf.Cos(clock * 6.2832f / Mathf.Max(0.4f, glowFadeCycleSeconds) + pool.phase);
                strength = look.glowOpacity * glowOpacityAll * Mathf.Lerp(glowFadeLowest, 1f, fade);
                mainWave = 1f;
                highlightWave = fade;
            }

            for (int g = 0; g < pool.glow.Count; g++)
            {
                GlowLayer layer = pool.glow[g];
                if (layer.sr == null) continue;

                layer.sr.enabled = on;
                if (!on) continue;

                // The mode can be changed while playing: swap the material when this layer's kind changes.
                bool soft = LayerIsSoft(layer.layer);
                if (soft != layer.soft)
                {
                    layer.soft = soft;
                    Material material = MaterialFor(soft);
                    if (material != null) layer.sr.sharedMaterial = material;
                }

                // An additive layer on top of a soft one is kept gentler, or the two together would be too much.
                float gain = (soft || glowMode == GlowMode.Additive) ? 1f : 0.6f;

                Color c;
                if (layer.layer == 0)
                {
                    c = look.glowColour;
                    c.a = Mathf.Clamp01(strength * (0.5f + 0.5f * mainWave) * gain);
                }
                else
                {
                    c = look.glowHighlight;
                    c.a = Mathf.Clamp01(strength * 0.9f * highlightWave * gain);
                }
                layer.sr.color = c;
            }
        }
    }

    private void DestroyPools()
    {
        for (int i = 0; i < pools.Count; i++) DestroyPoolGlow(pools[i]);
        pools.Clear();
        bakeQueue.Clear();
        bakeNext = 0;
        bakePending = false;
    }

    private void DestroyPoolGlow(Pool pool)
    {
        List<GlowLayer> glow = pool.glow;
        for (int g = 0; g < glow.Count; g++)
        {
            if (glow[g].go != null) Destroy(glow[g].go);
            if (glow[g].sprite != null) Destroy(glow[g].sprite);
            if (glow[g].tex != null) Destroy(glow[g].tex);
        }
        glow.Clear();
        pool.blocks.Clear();
    }

    // One line in the Console saying what was found, but only when it differs from the last one.
    private string WallNames()
    {
        List<string> names = new List<string>();
        for (int i = 0; i < wallMaps.Count; i++)
        {
            if (wallMaps[i] != null) names.Add(wallMaps[i].name);
        }
        return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
    }

    private void LogSetup()
    {
        if (!logSetup) return;

        int lavaTiles = 0;
        int waterTiles = 0;
        int glowSprites = 0;
        string shifted = "";
        string perPool = "";
        for (int i = 0; i < pools.Count; i++)
        {
            if (pools[i].kind == Lava) lavaTiles += pools[i].cells.Count;
            else waterTiles += pools[i].cells.Count;
            glowSprites += pools[i].glow.Count;
            perPool += (perPool.Length > 0 ? "; " : "") + (pools[i].kind == Lava ? "lava" : "water") + " on '" + pools[i].map.name + "': " +
                       pools[i].cells.Count + " tile(s), " + pools[i].glow.Count + " glow layer(s)";

            Vector2 o = pools[i].artOffset;
            if (o != Vector2.zero) shifted += " '" + pools[i].map.name + "' by (" + o.x.ToString("0.##") + ", " + o.y.ToString("0.##") + ")";
        }

        string message = "HazardTileFx: found " + lavaTiles + " lava and " + waterTiles + " water tile(s)" + (perPool.Length > 0 ? " [" + perPool + "]" : "") +
                         (lavaTiles + waterTiles == 0 ? " (nothing matched: check the tile names, see FloorManager's Lava Name / Water Name)" : "") +
                         ". Walls: " + WallNames() + (autoWalls ? " (found by themselves)" : " (set by hand)") +
                         ". Drawn on sorting layer '" + SortingLayer.IDToName(pieceLayerId) + "', glow at order " + glowOrder + ", pieces at order " + pieceOrder +
                         ". Glow: " + glowSprites + " baked layer(s), " +
                         (shaderOk ? glowMode.ToString() + " (shader found)" : (shaderGlow ? "plain overlay (Shader Glow is on but no glow shader was found, see 'Glow Shader')" : "plain overlay (Shader Glow is off)")) +
                         (shifted.Length > 0 ? ". Tile art is drawn off its grid cells, so the glow was shifted to match:" + shifted : "") + ".";

        if (message == lastLog) return;
        lastLog = message;
        Debug.Log(message, this);
    }

    // ------------------------------------------------------------ what is on screen

    private bool ViewRect(out Rect rect)
    {
        Camera cam = Camera.main;
        if (cam == null || !cam.orthographic)
        {
            rect = new Rect();
            return false;
        }

        float halfHeight = cam.orthographicSize + 1f;
        float halfWidth = cam.orthographicSize * cam.aspect + 1f;
        Vector3 c = cam.transform.position;
        rect = new Rect(c.x - halfWidth, c.y - halfHeight, halfWidth * 2f, halfHeight * 2f);
        return true;
    }

    // The tiles worth popping pieces out of: the ones near the camera. Refreshed a few times a second.
    private void RefreshVisible()
    {
        Rect view;
        bool haveView = ViewRect(out view);

        for (int i = 0; i < pools.Count; i++)
        {
            Pool pool = pools[i];
            pool.visible.Clear();
            if (pool.map == null) continue;

            if (!haveView)
            {
                pool.visible.AddRange(pool.cells);
                continue;
            }

            Vector3Int a = pool.map.WorldToCell(new Vector3(view.xMin, view.yMin, 0f));
            Vector3Int b = pool.map.WorldToCell(new Vector3(view.xMax, view.yMax, 0f));
            int x0 = Mathf.Min(a.x, b.x), x1 = Mathf.Max(a.x, b.x);
            int y0 = Mathf.Min(a.y, b.y), y1 = Mathf.Max(a.y, b.y);

            for (int c = 0; c < pool.cells.Count; c++)
            {
                Vector3Int cell = pool.cells[c];
                if (cell.x >= x0 && cell.x <= x1 && cell.y >= y0 && cell.y <= y1) pool.visible.Add(cell);
            }
        }
    }

    private bool PickVisibleCell(int kind, out Pool pool, out Vector3Int cell)
    {
        pool = null;
        cell = Vector3Int.zero;

        int total = 0;
        for (int i = 0; i < pools.Count; i++)
        {
            if (pools[i].kind == kind) total += pools[i].visible.Count;
        }
        if (total == 0) return false;

        int roll = Random.Range(0, total);
        for (int i = 0; i < pools.Count; i++)
        {
            Pool p = pools[i];
            if (p.kind != kind) continue;
            if (roll < p.visible.Count)
            {
                pool = p;
                cell = p.visible[roll];
                return true;
            }
            roll -= p.visible.Count;
        }
        return false;
    }

    // Which lava / water tile is under this point? Lava wins where both are on one cell.
    private bool FindHazard(Vector2 point, out Pool pool, out Vector3Int cell)
    {
        pool = null;
        cell = Vector3Int.zero;

        for (int i = 0; i < pools.Count; i++)
        {
            Pool p = pools[i];
            if (p.map == null) continue;

            Vector3Int c = p.map.WorldToCell(point);
            c.z = 0;
            if (!p.set.Contains(c)) continue;

            if (pool == null || p.kind == Lava)
            {
                pool = p;
                cell = c;
            }
        }
        return pool != null;
    }

    // ------------------------------------------------------------ the players

    private Vector2 FeetPoint(CoopHealth player)
    {
        if (floorManager != null) return floorManager.HazardPointOf(player);   // the same spot that decides who gets burned
        return player.transform.position;
    }

    private void TrackPlayers(float dt)
    {
        bool blocked = FloorController.BlocksInput;   // black screen: nobody is walking

        for (int n = 1; n <= MaxPlayers; n++)
        {
            Walker w = walkers[n];
            CoopHealth p = CoopHealth.Get(n);
            if (blocked || p == null || !p.IsAlive || !CoopRules.Counts(n))
            {
                w.has = false;
                w.kind = None;
                continue;
            }

            Vector2 feet = FeetPoint(p);
            bool first = !w.has;
            float moved = 0f;
            bool teleported = false;
            if (w.has)
            {
                moved = (feet - w.last).magnitude;
                if (moved > TeleportDistance)
                {
                    teleported = true;
                    moved = 0f;
                }
            }
            w.last = feet;
            w.has = true;

            Pool pool;
            Vector3Int cell;
            int kind = FindHazard(feet, out pool, out cell) ? pool.kind : None;
            if (kind != None && !(kind == Lava ? lava : water).enabled) kind = None;

            if (kind != w.kind)
            {
                if (kind != None && !first && !teleported) Splash(pool, cell, feet);
                w.kind = kind;
                w.distance = 0f;
            }

            if (kind == None)
            {
                w.doubtMap = null;
                w.doubt = 0f;
                continue;
            }

            CheckWallDoubt(w, feet, dt);

            // Every time the player has walked one "Step Distance" over the tile, that is a step. No speed limit to pass: positions
            // that only change in physics steps (so some frames show no movement at all) still add up to the right distance.
            if (moved > MinMove) w.distance += moved;
            if (w.distance >= stepDistance && Time.time - w.lastStepTime >= minStepSeconds)
            {
                w.distance = (w.distance - stepDistance > stepDistance) ? 0f : w.distance - stepDistance;
                w.lastStepTime = Time.time;
                Step(pool, cell, feet);
            }
        }
    }

    // One step on lava or water: a sound and a few pieces.
    private void Step(Pool pool, Vector3Int cell, Vector2 feet)
    {
        Look look = pool.kind == Lava ? lava : water;
        PlaySound(look, ClipsFor(look, false), feet);
        EmitPieces(pool, cell, feet, RollInt(stepPieces), Multiplier(look.walkingLevel));
    }

    // A player has just stepped onto lava or water.
    private void Splash(Pool pool, Vector3Int cell, Vector2 feet)
    {
        Look look = pool.kind == Lava ? lava : water;
        PlaySound(look, ClipsFor(look, true), feet);
        EmitPieces(pool, cell, feet, RollInt(splashPieces), Multiplier(look.walkingLevel));
    }

    // Splash clips for a splash, step clips for a step; if one list is empty the other one is used.
    private static AudioClip[] ClipsFor(Look look, bool splash)
    {
        bool haveSplash = look.splashClips != null && look.splashClips.Length > 0;
        bool haveStep = look.stepClips != null && look.stepClips.Length > 0;

        if (splash) return haveSplash ? look.splashClips : look.stepClips;
        return haveStep ? look.stepClips : look.splashClips;
    }

    private void EmitPieces(Pool pool, Vector3Int cell, Vector2 feet, int baseCount, float level)
    {
        if (!particlesEnabled || level <= 0f) return;

        int count = Mathf.RoundToInt(baseCount * level);
        for (int i = 0; i < count; i++)
        {
            Vector2 start = feet + new Vector2(Random.Range(-0.12f, 0.12f), Random.Range(-0.12f, 0.12f));

            Vector2 ignored;
            Color colour;
            SampleTile(pool, cell, out ignored, out colour);   // only the colour: the piece starts at the player's feet
            SpawnHop(start, colour, RollFloat(walkingHopSeconds));
        }
    }

    // ------------------------------------------------------------ ambient hops

    private void TickAmbient(float dt)
    {
        for (int kind = 0; kind < KindCount; kind++)
        {
            ambientTimer[kind] -= dt;
            if (ambientTimer[kind] > 0f) continue;

            Look look = kind == Lava ? lava : water;
            float level = Multiplier(look.ambientLevel);
            if (!look.enabled || level <= 0f)
            {
                ambientTimer[kind] = 0.5f;
                continue;
            }

            ambientTimer[kind] = RollFloat(splashEverySeconds) / level;

            // A few tries, so a tile that lies under a wall doesn't swallow the splash.
            for (int attempt = 0; attempt < 6; attempt++)
            {
                Pool pool;
                Vector3Int cell;
                if (!PickVisibleCell(kind, out pool, out cell)) break;
                if (AmbientSplash(pool, cell)) break;
            }
        }
    }

    // A burst of droplets thrown up and out of one spot on the lava / water.
    private bool AmbientSplash(Pool pool, Vector3Int cell)
    {
        Look look = pool.kind == Lava ? lava : water;

        Vector2 origin;
        Color tileColour;
        SampleTile(pool, cell, out origin, out tileColour);
        if (IsWallAt(origin)) return false;

        Color bright = Color.Lerp(tileColour, look.glowHighlight, splashBrighten);
        bright.a = 1f;

        int count = RollInt(splashDroplets);
        for (int i = 0; i < count; i++)
        {
            Vector2 start = origin + new Vector2(Random.Range(-0.08f, 0.08f), Random.Range(-0.05f, 0.05f));
            SpawnHop(start, bright, RollFloat(splashSeconds), splashReachPixels, splashHeightPixels, splashDropletPixels);
        }
        return true;
    }

    // ------------------------------------------------------------ the pieces

    // Picks a random solid pixel of the tile's sprite and returns its colour and where on the tile it is. This is the "one sprite
    // taken as a colour". Always gives a usable answer: the tile's middle and the fallback colour if the pixels can't be read.
    private bool SampleTile(Pool pool, Vector3Int cell, out Vector2 world, out Color colour)
    {
        Look look = pool.kind == Lava ? lava : water;
        Vector3 centre = pool.map.GetCellCenterWorld(cell);
        Vector2 artCentre = new Vector2(centre.x + pool.artOffset.x, centre.y + pool.artOffset.y);
        world = artCentre;
        colour = look.fallbackColour;

        Sprite sprite = pool.map.GetSprite(cell);
        if (sprite == null) return false;

        RawSprite raw = ReadSprite(sprite);
        if (raw == null || raw.solid == null || raw.solid.Length == 0) return false;

        int index = raw.solid[Random.Range(0, raw.solid.Length)];
        int px = index % raw.w;
        int py = index / raw.w;

        // Where that pixel is, on the sprite as it is drawn.
        Vector3 scale = pool.map.transform.lossyScale;
        float spriteWidth = sprite.rect.width / Mathf.Max(0.0001f, sprite.pixelsPerUnit) * scale.x;
        float spriteHeight = sprite.rect.height / Mathf.Max(0.0001f, sprite.pixelsPerUnit) * scale.y;
        world = new Vector2(artCentre.x + ((px + 0.5f) / raw.w - 0.5f) * spriteWidth,
                            artCentre.y + ((py + 0.5f) / raw.h - 0.5f) * spriteHeight);

        Color c = raw.pixels[index] * pool.map.GetColor(cell) * pool.map.color;   // the tile's tint counts too
        c.a = 1f;
        colour = c;
        return true;
    }

    private void EnsureHops()
    {
        if (hops != null) return;
        EnsureRoot();

        Sprite sq = Square();
        hops = new Hop[Mathf.Clamp(maxPieces, 4, 256)];
        for (int i = 0; i < hops.Length; i++)
        {
            GameObject go = new GameObject("piece");
            go.transform.SetParent(root.transform, false);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sq;
            if (plainMaterial != null) sr.sharedMaterial = plainMaterial;   // the same unlit material as the glow
            sr.sortingLayerID = pieceLayerId;
            sr.sortingOrder = pieceOrder;
            sr.enabled = false;

            hops[i] = new Hop { t = go.transform, sr = sr };
        }
    }

    private void SpawnHop(Vector2 start, Color colour, float seconds)
    {
        SpawnHop(start, colour, seconds, hopDistancePixels, hopHeightPixels, pieceSizePixels);
    }

    private void SpawnHop(Vector2 start, Color colour, float seconds, Vector2 reachPixels, Vector2 heightPixels, Vector2 sizePixels)
    {
        if (IsWallAt(start)) return;   // never start inside a wall

        EnsureHops();

        Hop hop = null;
        for (int i = 0; i < hops.Length; i++)
        {
            if (!hops[i].active)
            {
                hop = hops[i];
                break;
            }
        }
        if (hop == null) return;   // every piece is busy

        float distance = RollFloat(reachPixels) / pixelsPerUnit;
        float height = RollFloat(heightPixels) / pixelsPerUnit;

        // Try a few directions and keep the one that gets furthest before a wall (all of them are fine when there are no walls).
        Vector2 end = start;
        float best = -1f;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            float angle = Random.value * 6.2832f;
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 reached = ReachableEnd(start, dir, distance);
            float reachedDistance = (reached - start).magnitude;
            if (reachedDistance > best)
            {
                best = reachedDistance;
                end = reached;
            }
            if (reachedDistance >= distance * 0.99f) break;
        }

        hop.from = start;
        hop.to = end;
        hop.height = FitHeight(start, end, height);
        hop.life = Mathf.Max(0.1f, seconds);
        hop.age = 0f;
        hop.size = Mathf.Max(0.5f, RollFloat(sizePixels)) / pixelsPerUnit;
        hop.colour = colour;
        hop.active = true;
        activeHops++;

        hop.t.position = new Vector3(start.x, start.y, 0f);
        hop.t.localScale = new Vector3(hop.size, hop.size, 1f);
        hop.sr.sortingLayerID = pieceLayerId;
        hop.sr.sortingOrder = pieceOrder;
        Color c = colour;
        c.a = 0f;
        hop.sr.color = c;
        hop.sr.enabled = true;
    }

    // The furthest point along a direction (up to "distance") that is still clear of walls.
    private Vector2 ReachableEnd(Vector2 start, Vector2 dir, float distance)
    {
        if (!HasWalls) return start + dir * distance;

        const float step = 0.1f;
        Vector2 last = start;
        float travelled = 0f;
        while (travelled < distance)
        {
            travelled = Mathf.Min(distance, travelled + step);
            Vector2 p = start + dir * travelled;
            if (IsNearWall(p)) break;
            last = p;
        }
        return last;
    }

    // The jump is drawn higher up the screen than the ground it flies over, so a piece under a wall must jump lower (or not at all).
    private float FitHeight(Vector2 start, Vector2 end, float height)
    {
        if (!HasWalls) return height;

        Vector2 quarter = Vector2.Lerp(start, end, 0.25f);
        Vector2 middle = Vector2.Lerp(start, end, 0.5f);
        Vector2 threeQuarters = Vector2.Lerp(start, end, 0.75f);

        for (int i = 0; i < 4; i++)
        {
            float h = height * (1f - i * 0.33f);
            if (h <= 0.001f) return 0f;

            Vector2 lift = new Vector2(0f, h);
            Vector2 liftSides = new Vector2(0f, h * 0.75f);
            if (!IsNearWall(middle + lift) && !IsNearWall(quarter + liftSides) && !IsNearWall(threeQuarters + liftSides)) return h;
        }
        return 0f;
    }

    private void UpdateHops(float dt)
    {
        if (hops == null || activeHops == 0) return;

        for (int i = 0; i < hops.Length; i++)
        {
            Hop h = hops[i];
            if (!h.active) continue;

            h.age += dt;
            float t = h.age / h.life;
            if (t >= 1f)
            {
                h.active = false;
                h.sr.enabled = false;
                activeHops--;
                continue;
            }

            // Sideways at an even pace, up and down in an arc: a hop.
            Vector2 pos = Vector2.Lerp(h.from, h.to, t);
            pos.y += h.height * 4f * t * (1f - t);
            h.t.position = new Vector3(pos.x, pos.y, 0f);

            float size = h.size * Mathf.Lerp(1f, 0.6f, t);
            h.t.localScale = new Vector3(size, size, 1f);

            float appear = Mathf.Clamp01(t / 0.12f);
            float fade = fadeStartsAt >= 1f ? 1f : 1f - Mathf.Clamp01((t - fadeStartsAt) / (1f - fadeStartsAt));
            Color c = h.colour;
            c.a = appear * fade;
            h.sr.color = c;
        }
    }

    private void ClearHops()
    {
        if (hops == null) return;
        for (int i = 0; i < hops.Length; i++)
        {
            hops[i].active = false;
            hops[i].sr.enabled = false;
        }
        activeHops = 0;
    }

    // ------------------------------------------------------------ sound

    private void EnsureSources()
    {
        if (sources != null) return;
        EnsureRoot();

        sources = new AudioSource[6];   // a few at once, each with its own pitch
        for (int i = 0; i < sources.Length; i++)
        {
            GameObject go = new GameObject("sound");
            go.transform.SetParent(root.transform, false);

            AudioSource s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = false;
            s.outputAudioMixerGroup = mixerGroup;
            sources[i] = s;
        }
    }

    private void PlaySound(Look look, AudioClip[] clips, Vector2 where)
    {
        if (!soundEnabled || !look.sound || clips == null || clips.Length == 0) return;

        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (clip == null) return;

        EnsureSources();
        AudioSource s = sources[nextSource];
        nextSource = (nextSource + 1) % sources.Length;

        s.transform.position = new Vector3(where.x, where.y, 0f);
        s.Stop();
        s.clip = clip;
        s.volume = Mathf.Clamp01(RollFloat(look.volume));
        s.pitch = Mathf.Max(0.05f, RollFloat(look.pitch));
        s.spatialBlend = spatialBlend;
        s.Play();
    }

    // ------------------------------------------------------------ reading a sprite's pixels

    private static RawSprite ReadSprite(Sprite sprite)
    {
        RawSprite cached;
        if (pixelCache.TryGetValue(sprite, out cached)) return cached;

        RawSprite result = null;
        try
        {
            Texture2D tex = sprite.texture;
            Rect rect = sprite.textureRect;
            int x = Mathf.RoundToInt(rect.x), y = Mathf.RoundToInt(rect.y);
            int w = Mathf.RoundToInt(rect.width), h = Mathf.RoundToInt(rect.height);

            Color[] pixels = null;
            if (tex.isReadable)
            {
                try { pixels = tex.GetPixels(x, y, w, h); }
                catch { pixels = null; }   // e.g. a compressed format: fall through to the GPU read
            }
            if (pixels == null) pixels = ReadViaGpu(tex, x, y, w, h);

            if (pixels != null)
            {
                List<int> solid = new List<int>(pixels.Length);
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].a >= 0.2f) solid.Add(i);
                }
                result = new RawSprite { pixels = pixels, w = w, h = h, solid = solid.ToArray() };
            }
        }
        catch (System.Exception)
        {
            result = null;
        }

        if (pixelCache.Count > 256) pixelCache.Clear();   // a safety cap
        pixelCache[sprite] = result;
        return result;
    }

    // Works on a texture that does NOT have Read/Write enabled: copy it to a temporary render texture and read that.
    private static Color[] ReadViaGpu(Texture2D tex, int x, int y, int w, int h)
    {
        RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
        RenderTexture previous = RenderTexture.active;
        Texture2D copy = null;
        try
        {
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(x, y, w, h), 0, 0);
            return copy.GetPixels();
        }
        catch (System.Exception)
        {
            return null;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            if (copy != null) Destroy(copy);
        }
    }

    // A 1x1 white sprite one world unit wide, shared by every piece (each piece scales and tints it).
    private static Sprite Square()
    {
        if (square != null) return square;

        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        square = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
        return square;
    }

    // ------------------------------------------------------------ small helpers

    private static float Multiplier(FxLevel level)
    {
        switch (level)
        {
            case FxLevel.Low: return 0.5f;
            case FxLevel.Medium: return 1f;
            case FxLevel.High: return 2f;
            default: return 0f;
        }
    }

    // Random number between two values, whichever order they were typed in.
    private static float RollFloat(Vector2 range)
    {
        return Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y));
    }

    // Random whole number between two values, BOTH included.
    private static int RollInt(Vector2Int range)
    {
        return Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y) + 1);
    }
}
