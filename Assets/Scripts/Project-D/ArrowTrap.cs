using UnityEngine;

/// <summary>
/// Fires arrows out of a tile. Put it on an empty object that sits on the emitter tile (or drag the emitter into Emitter).
/// This is the trap-system ArrowTrap (TrapBase), the one TrapPlacer puts into the floor. Polarity Shift has its own: PolarityArrowTrap.
///
/// The cycle (see TrapBase): the trap waits, shows a flashing warning marker at the muzzle for "Warn Seconds", then fires ONE arrow
/// along its aim (TrapArrow flies it), then rests for Interval.
///
///   Aim            Right / Up / Left / Down, or Custom with an angle. TrapPlacer aims it into the room with Aim().
///   Arrow          Speed, Max Range, Hit Radius, size / colour / sprite. Arrow Prefab is optional (a prefab can carry a sprite, or a TrapArrow).
///   Obstacle Mask  the layer(s) of your WALL colliders. The arrow stops at the first one. Empty = it flies its whole Max Range.
///   Damage         Medium value (Hard hits twice as hard, Easy half), through TrapDamage, so Invincible and the CoopRules apply.
///
/// Players are found by their own collider box, so no layers are needed for them. A jumping player is never hit.
/// </summary>
[AddComponentMenu("Traps/Arrow Trap")]
public class ArrowTrap : TrapBase
{
    [Header("Where it shoots from")]
    [Tooltip("The emitter tile's object. Leave EMPTY to shoot from this object itself.")]
    [SerializeField] private Transform emitter;
    [Tooltip("Moves the emitter to the middle of its tile cell when the floor starts.")]
    [SerializeField] private bool snapToCell = true;

    [Header("Aim")]
    [SerializeField] private TrapDirection direction = TrapDirection.Right;
    [Tooltip("Only used when Direction is Custom. Degrees: 0 = right, 90 = up, 180 = left, 270 = down.")]
    [SerializeField] private float customAngle = 0f;

    [Header("Arrow")]
    [Tooltip("Optional. A prefab for the arrow: it can carry its own sprite, or a TrapArrow script. Leave empty and a plain bar is used.")]
    [SerializeField] private GameObject arrowPrefab;
    [Tooltip("Optional picture for the arrow when there is no Arrow Prefab. Empty = a plain bar of Arrow Size.")]
    [SerializeField] private Sprite arrowSprite;
    [Tooltip("Size of the plain bar (world units). Only used when there is no sprite and no prefab.")]
    [SerializeField] private Vector2 arrowSize = new Vector2(0.6f, 0.12f);
    [SerializeField] private Color arrowColor = new Color(1f, 0.85f, 0.3f, 1f);
    [Tooltip("World units per second.")]
    [SerializeField, Min(0.5f)] private float arrowSpeed = 8f;
    [Tooltip("How far the arrow flies when nothing stops it (world units).")]
    [SerializeField, Min(0.5f)] private float maxRange = 14f;
    [Tooltip("Where the arrow starts, in front of the emitter. Keep it a bit more than half a tile so it starts clear of the emitter's wall tile.")]
    [SerializeField, Min(0f)] private float startOffset = 0.55f;
    [Tooltip("How far from the arrow a player's box may be and still be hit.")]
    [SerializeField, Min(0.01f)] private float hitRadius = 0.15f;
    [Tooltip("The layer(s) of your WALL colliders. The arrow stops at the first one. Empty = the arrow always flies its whole Max Range, through walls.")]
    [SerializeField] private LayerMask obstacleMask = 0;
    [SerializeField] private int sortingOrder = 6;
    [Tooltip("Medium damage of ONE arrow.")]
    [SerializeField, Min(0f)] private float damage = 10f;

    [Header("Warning")]
    [Tooltip("The little square that flashes at the muzzle during the warning.")]
    [SerializeField] private Color warnColor = new Color(1f, 0.25f, 0.25f, 1f);
    [SerializeField, Min(0.05f)] private float warnMarkerSize = 0.3f;

    private Transform source;
    private SpriteRenderer marker;

    /// <summary>The way the arrow flies.</summary>
    public Vector2 AimDirection { get { return TrapGeometry.DirectionOf(direction, customAngle); } }

    /// <summary>Aims the trap at any direction (TrapPlacer uses this to point a trap into the room it was put in).</summary>
    public void Aim(Vector2 aim)
    {
        if (aim.sqrMagnitude < 0.0001f) return;
        direction = TrapDirection.Custom;
        customAngle = TrapGeometry.AngleOf(aim);
    }

    // ------------------------------------------------------------ setup

    protected override void OnEnable()
    {
        base.OnEnable();

        source = emitter != null ? emitter : transform;
        if (snapToCell) SnapToCell(source);
    }

    private void EnsureMarker()
    {
        if (marker != null) return;

        GameObject go = new GameObject("Arrow Warning");
        go.transform.SetParent(transform, false);

        marker = go.AddComponent<SpriteRenderer>();
        marker.sprite = TrapFloor.WhiteSprite;
        marker.sortingOrder = sortingOrder + 1;
        marker.enabled = false;
    }

    private void PlaceMarker()
    {
        Transform from = source != null ? source : transform;
        Vector2 dir = AimDirection;
        Vector3 p = from.position;

        marker.transform.position = new Vector3(p.x + dir.x * 0.36f, p.y + dir.y * 0.36f, p.z);
        marker.transform.localScale = new Vector3(warnMarkerSize, warnMarkerSize, 1f);
    }

    // ------------------------------------------------------------ the cycle

    // FireSeconds stays 0 (from TrapBase): an arrow is an instant shot, the arrow itself keeps flying afterwards.

    protected override void OnWarnBegin()
    {
        EnsureMarker();
        PlaceMarker();
        marker.color = warnColor;
        marker.enabled = true;
    }

    protected override void OnWarnTick(float progress)
    {
        if (marker == null) return;

        PlaceMarker();
        marker.color = Mathf.Repeat(Time.time * 10f, 1f) < 0.5f ? Color.white : warnColor;
    }

    protected override void OnFireBegin()
    {
        Transform from = source != null ? source : transform;
        Vector2 dir = AimDirection;
        Vector3 origin = from.position;
        Vector3 start = new Vector3(origin.x + dir.x * startOffset, origin.y + dir.y * startOffset, origin.z);

        Transform parent = transform.parent;   // arrows live next to the trap, so a placed floor's traps and arrows go away together
        GameObject go;
        if (arrowPrefab != null)
        {
            go = Instantiate(arrowPrefab, start, Quaternion.identity, parent);
        }
        else
        {
            go = new GameObject("Arrow");
            go.transform.SetParent(parent, false);
            go.transform.position = start;
        }

        TrapArrow arrow = go.GetComponent<TrapArrow>();
        if (arrow == null) arrow = go.AddComponent<TrapArrow>();
        arrow.Launch(dir, arrowSpeed, hitRadius, damage, maxRange, obstacleMask, arrowSprite, arrowSize, arrowColor, sortingOrder, logEvents);
    }

    protected override void OnFireEnd()
    {
        if (marker != null) marker.enabled = false;
    }

    protected override void ClearEffects()
    {
        if (marker != null) marker.enabled = false;
    }

    // ------------------------------------------------------------ editor helper

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();

        Transform from = emitter != null ? emitter : transform;
        Vector2 dir = AimDirection;
        Vector3 a = from.position + (Vector3)(dir * startOffset);

        Gizmos.color = new Color(1f, 0.8f, 0.2f, 1f);
        Gizmos.DrawLine(a, a + (Vector3)(dir * maxRange));
    }
}
