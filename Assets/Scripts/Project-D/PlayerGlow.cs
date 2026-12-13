using UnityEngine;
using Ilumisoft.HealthSystem;

/// <summary>
/// A colour glow BEHIND one player, so you can tell at a glance who is Player 1 and who is Player 2. It uses the FloorDoor colours
/// (blue = Player 1, orange = Player 2), so a player matches the door they have to stand on.
///
/// The glow is a coloured halo around the character that breathes a little. It is always drawn one step behind the character,
/// and nothing is washed over the character's own picture.
///
/// SET UP: put it on the player prefab(s): Player 1 and Player 2, or the one shared prefab. Nothing else to wire up. The player number is
/// read from CoopHealth every frame, so it follows the hub's slot even when one prefab is shared or a player respawns.
/// Leave Sprite empty to use the same picture PlayerEffects uses (the player's own SpriteRenderer, else the first one under it).
///
/// With a single player in the game the glow stays off (tick Show In Single Player to change that). It fades in and out.
///
/// PLAYERDAMAGEEFFECTS: that script (low-health sparks, smoke, dimming, going black) sits next to this one and talks to it through two
/// properties: Darkness (0 = normal, 1 = pitch black, so the whole character darkens) and GlowSuppressed (switches the glow off,
/// which PlayerDamageEffects does when the player reaches 0 health). Nothing else needs wiring.
///
/// DRAW ORDER: this runs after the other scripts' LateUpdate, so if the jump (or anything else) changes the character's sorting
/// layer or order, the halo reads the final value and goes behind it.
///
/// OTHER SCRIPTS THAT RECOLOUR THE SPRITE (PlayerEffects' gold invincibility pulse, a hit flash...): this only touches the sprite's
/// colour to darken it. PlayerEffects asks BaseColor for the sprite's clean colour, so its pulse never picks up the darkening.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(32000)]   // after anything that changes the character's draw order
public class PlayerGlow : MonoBehaviour
{
    private const int MaxPlayers = 2;

    [Header("When")]
    [Tooltip("Off: the glow only shows while two or more players are in the game, so a lone player stays plain. On: always show it.")]
    [SerializeField] private bool showInSinglePlayer = false;

    [Header("Colours (the same as the FloorDoor colours, so a player matches the door they should stand on)")]
    [SerializeField] private Color player1Color = new Color(0.25f, 0.55f, 1f, 1f);     // blue
    [SerializeField] private Color player2Color = new Color(1f, 0.6f, 0.15f, 1f);      // orange

    [Header("Character")]
    [Tooltip("The character picture the halo sits behind. Leave EMPTY to use the same one PlayerEffects uses.")]
    [SerializeField] private SpriteRenderer sprite;
    [Tooltip("How fast the glow takes on the player's colour and fades in and out. Higher = quicker.")]
    [SerializeField, Min(0.1f)] private float colourSpeed = 10f;

    [Header("Glow (a coloured halo behind the character)")]
    [SerializeField] private bool halo = true;
    [Tooltip("How bright the halo is at its brightest. 0 = invisible, 1 = solid colour.")]
    [SerializeField, Range(0f, 1f)] private float haloStrength = 0.6f;
    [Tooltip("How much bigger than the character the halo is. 1.15 = a thin outline, 1.3 = a fat one.")]
    [SerializeField, Range(1f, 1.5f)] private float haloSize = 1.15f;
    [Tooltip("How much the halo breathes. 0 = steady, 1 = fades right down and back up.")]
    [SerializeField, Range(0f, 1f)] private float haloPulse = 0.3f;
    [Tooltip("How fast the halo breathes. Higher = quicker.")]
    [SerializeField, Min(0.1f)] private float haloPulseSpeed = 3f;

    private CoopHealth health;
    private PlayerInputSource input;
    private SpriteRenderer haloSprite;
    private Transform haloTransform;

    private Color baseColor = Color.white;                // the picture's own colour, without our darkening (valid while hasWritten)
    private Color lastWritten = Color.white;              // what we last put on the sprite, to notice anyone else changing it
    private bool hasWritten;
    private Color glowHue = Color.white;                  // the halo's colour
    private float haloAlpha;

    /// <summary>
    /// Set by PlayerDamageEffects. 0 = the character looks normal, 1 = pitch black (and the halo dims with it),
    /// so the whole character darkens. Leave it at 0 if you are not using PlayerDamageEffects.
    /// </summary>
    public float Darkness { get; set; }

    /// <summary>Set by PlayerDamageEffects. True: the glow fades out, whatever else is going on.</summary>
    public bool GlowSuppressed { get; set; }

    /// <summary>
    /// The sprite's colour as everybody else left it: WITHOUT this script's darkening. Safe to read at any time (PlayerEffects uses it
    /// as the colour to pulse from and to go back to).
    /// </summary>
    public Color BaseColor
    {
        get
        {
            if (sprite == null) return Color.white;
            return (hasWritten && Same(sprite.color, lastWritten)) ? baseColor : sprite.color;
        }
    }

    /// <summary>The glow colour of a player (1 or 2). Handy for a HUD that should match.</summary>
    public Color ColourOf(int playerNumber)
    {
        return playerNumber == 1 ? player1Color : player2Color;
    }

    // ------------------------------------------------------------ setup

    private void Awake()
    {
        health = GetComponent<CoopHealth>();
        if (health == null) health = GetComponentInParent<CoopHealth>();

        if (sprite == null) sprite = GetComponent<SpriteRenderer>();
        if (sprite == null) sprite = GetComponentInChildren<SpriteRenderer>();
        if (sprite == null)
        {
            Debug.LogWarning("PlayerGlow on '" + name + "': it found no SpriteRenderer to glow behind. Drag the player's sprite into Sprite. " +
                             "This glow is switched off until you do.", this);
            enabled = false;
        }
    }

    private void OnDisable()
    {
        // Switched off (Player 2 removed, or the whole player turned off): give the picture its own colour back and leave nothing behind.
        if (sprite != null && hasWritten && Same(sprite.color, lastWritten)) sprite.color = baseColor;
        hasWritten = false;
        glowHue = Color.white;
        haloAlpha = 0f;
        if (haloSprite != null) haloSprite.enabled = false;
    }

    private void OnDestroy()
    {
        if (haloSprite != null) Destroy(haloSprite.gameObject);
    }

    // ------------------------------------------------------------ running

    private void LateUpdate()
    {
        Color own = BaseColor;   // the picture's colour as everybody else left it, without our darkening

        int number = CurrentPlayerNumber();
        bool on = number >= 1 && number <= MaxPlayers && (showInSinglePlayer || PlayerInputSource.TwoPlayers) && !GlowSuppressed;

        // Not glowing: keep the last hue while the halo fades out.
        float k = 1f - Mathf.Exp(-colourSpeed * Time.deltaTime);
        if (on) glowHue = Color.Lerp(glowHue, ColourOf(number), k);

        float dark = Mathf.Clamp01(Darkness);

        if (dark > 0.002f)
        {
            Color mix = Color.Lerp(own, Color.black, dark);   // low power / out of power: darkens the picture
            mix.a = own.a;   // never change the picture's own transparency
            sprite.color = mix;

            baseColor = own;
            lastWritten = mix;
            hasWritten = true;
        }
        else if (hasWritten)
        {
            // No longer dark: hand the picture back untouched, and stop keeping watch over its colour.
            sprite.color = own;
            hasWritten = false;
        }

        UpdateHalo(on, k, own.a, dark);
    }

    private int CurrentPlayerNumber()
    {
        if (health != null) return health.PlayerNumber;

        if (input == null) input = GetComponent<PlayerInputSource>();
        return input != null ? input.playerNumber : 0;
    }

    // ------------------------------------------------------------ halo

    // A copy of the character's picture, a little bigger, coloured and drawn just behind it: the part that sticks out is the glow.
    private void UpdateHalo(bool on, float k, float spriteAlpha, float dark)
    {
        float target = (halo && on) ? haloStrength : 0f;
        haloAlpha = Mathf.Lerp(haloAlpha, target, k);

        Sprite shape = sprite.sprite;
        if (haloAlpha <= 0.005f || shape == null || !sprite.enabled)
        {
            if (haloSprite != null) haloSprite.enabled = false;
            return;
        }

        if (haloSprite == null) CreateHalo();

        // Follow the character's current frame, direction and drawing order.
        if (haloSprite.sprite != shape) haloSprite.sprite = shape;
        haloSprite.flipX = sprite.flipX;
        haloSprite.flipY = sprite.flipY;
        haloSprite.sortingLayerID = sprite.sortingLayerID;
        haloSprite.sortingOrder = sprite.sortingOrder - 1;

        // Grow around the picture's centre, not its pivot (a pivot at the feet would make the halo grow upward only).
        Vector3 centre = shape.bounds.center;
        if (sprite.flipX) centre.x = -centre.x;
        if (sprite.flipY) centre.y = -centre.y;
        centre.z = 0f;
        haloTransform.localPosition = centre * (1f - haloSize);
        haloTransform.localScale = new Vector3(haloSize, haloSize, 1f);

        // Breathes between full strength and (1 - Halo Pulse) of it; follows the picture's own transparency (fades, blinks),
        // and dies down with the character when the power is running out.
        float breathe = 1f - haloPulse * 0.5f * (1f + Mathf.Sin(Time.time * haloPulseSpeed));
        Color hue = glowHue;
        hue.a = Mathf.Clamp01(haloAlpha * breathe * spriteAlpha * (1f - dark));
        haloSprite.color = hue;
        haloSprite.enabled = true;
    }

    private void CreateHalo()
    {
        GameObject go = new GameObject("PlayerGlow Halo");
        go.layer = sprite.gameObject.layer;   // same camera layer, so split-screen cameras draw it too
        haloTransform = go.transform;
        haloTransform.SetParent(sprite.transform, false);
        haloSprite = go.AddComponent<SpriteRenderer>();
    }

    // ------------------------------------------------------------ helpers

    // Colours that differ by less than one shade of 255 count as the same.
    private static bool Same(Color a, Color b)
    {
        const float e = 0.004f;
        return Mathf.Abs(a.r - b.r) < e && Mathf.Abs(a.g - b.g) < e && Mathf.Abs(a.b - b.b) < e && Mathf.Abs(a.a - b.a) < e;
    }
}
