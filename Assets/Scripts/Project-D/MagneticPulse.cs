using System;
using System.Collections.Generic;
using UnityEngine;
using Ilumisoft.HealthSystem;

/// <summary>
/// The robot's magnetic pulse. Sits on the player object (PolarityRoom adds it for you when a room starts).
///
///   Switch polarity   X or right mouse      Attract (cyan) pulls metal toward the robot, Repel (orange) pushes it away.
///   Fire the pulse    Z or left mouse       a short burst (Pulse Duration) with a cooldown.
///
/// While a pulse is on, every MagneticCrate within Radius is steered by a force. The ROBOT'S POSITION decides the direction (toward it when attracting,
/// straight away from it when repelling). The strength falls off with distance: (1 - distance / radius) ^ Falloff Exponent, so a crate at the edge of the radius
/// barely stirs and one next to the robot moves fastest. Attract also fades to nothing inside Stop Distance, so the crate glides up to the robot and stops short of
/// it instead of ramming it. Movement, walls, corners and crate-to-crate contact are all left to the physics engine.
///
/// The glow (Polarity Aura) is always drawn UNDER the player: every frame it copies the sorting layer of the lowest sprite on the player and sits
/// one order below it, so it stays underneath however the player's own sorting changes (the Pulse Wave ring is an effect and is left on top).
///
/// The numbers below are the ones Polarity Shift's rooms were checked against (see the testing report); change them and the rooms may need a second look.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]   // its LateUpdate runs after whatever changes the player's sorting this frame
public class MagneticPulse : MonoBehaviour
{
    public static MagneticPulse Instance { get; private set; }
    public static event Action<PolarityMode> PolarityChanged;
    public static event Action PulseFired;

    [Header("Field")]
    [SerializeField, Min(0.5f)] private float radius = 6.5f;
    [Tooltip("Top speed a crate is steered toward, at point-blank range.")]
    [SerializeField, Min(0.1f)] private float maxSpeed = 12f;
    [Tooltip("Distance falloff: strength = (1 - distance / radius) ^ this. 1 = linear, below 1 = stays strong for longer.")]
    [SerializeField, Min(0.1f)] private float falloffExponent = 0.5f;
    [Tooltip("Attract stops pulling inside this distance (centre to centre) so the crate halts beside the robot instead of hitting it.")]
    [SerializeField, Min(0.5f)] private float stopDistance = 1.2f;
    [Tooltip("Attract speed = this x (distance - stop distance), so the crate slows smoothly as it arrives.")]
    [SerializeField, Min(0.1f)] private float approachGain = 5f;
    [Tooltip("How hard the force chases the desired speed.")]
    [SerializeField, Min(1f)] private float steerGain = 15f;

    [Header("Pulse")]
    [SerializeField, Min(0.05f)] private float pulseDuration = 0.55f;
    [SerializeField, Min(0.05f)] private float cooldown = 0.8f;

    public PolarityMode Polarity { get; private set; }
    public float Radius { get { return radius; } }
    public bool PulseActive { get { return pulseLeft > 0f; } }

    /// <summary>1 right after firing, falling to 0 when the pulse is ready again.</summary>
    public float CooldownFraction { get { return cooldown <= 0f ? 0f : Mathf.Clamp01(cooldownLeft / cooldown); } }

    private CoopHealth player;
    private float pulseLeft, cooldownLeft;
    private SpriteRenderer aura, wave;
    private readonly List<SpriteRenderer> sortScratch = new List<SpriteRenderer>();

    private void Awake()
    {
        player = GetComponent<CoopHealth>();
        if (player == null) player = GetComponentInParent<CoopHealth>();
        BuildVisuals();
    }

    private void OnEnable()
    {
        Instance = this;
        pulseLeft = 0f;
        if (PolarityChanged != null) PolarityChanged(Polarity);
    }

    private void OnDisable()
    {
        if (Instance == this) Instance = null;
        pulseLeft = 0f;
        if (wave != null) wave.enabled = false;
    }

    private Vector2 Origin
    {
        get { return player != null ? PolarityPlayer.Center(player) : (Vector2)transform.position; }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (cooldownLeft > 0f) cooldownLeft = Mathf.Max(0f, cooldownLeft - dt);

        bool alive = player == null || player.IsAlive;
        if (alive && !PolarityInput.Blocked)
        {
            if (PolarityInput.SwitchPressed()) Toggle();
            if (PolarityInput.PulsePressed() && cooldownLeft <= 0f) Fire();
        }

        UpdateVisuals();
    }

    private void LateUpdate()
    {
        KeepGlowUnderPlayer();
    }

    private void FixedUpdate()
    {
        if (pulseLeft <= 0f) return;
        pulseLeft -= Time.fixedDeltaTime;
        if (player != null && !player.IsAlive) { pulseLeft = 0f; return; }
        ApplyField();
    }

    public void Toggle()
    {
        Polarity = Polarity == PolarityMode.Attract ? PolarityMode.Repel : PolarityMode.Attract;
        if (PolarityChanged != null) PolarityChanged(Polarity);
    }

    public void SetPolarity(PolarityMode mode)
    {
        if (Polarity == mode) return;
        Polarity = mode;
        if (PolarityChanged != null) PolarityChanged(Polarity);
    }

    public void Fire()
    {
        pulseLeft = pulseDuration;
        cooldownLeft = cooldown;
        if (PulseFired != null) PulseFired();
    }

    private void ApplyField()
    {
        Vector2 origin = Origin;
        Color tint = PolarityColors.For(Polarity);

        for (int i = 0; i < MagneticCrate.All.Count; i++)
        {
            MagneticCrate crate = MagneticCrate.All[i];
            if (crate == null) continue;

            Vector2 toRobot = origin - crate.Position;
            float d = toRobot.magnitude;
            if (d < 0.05f || d >= radius) continue;

            float speed = maxSpeed * Mathf.Pow(1f - d / radius, falloffExponent);
            Vector2 dir;
            if (Polarity == PolarityMode.Attract)
            {
                dir = toRobot / d;
                speed = Mathf.Min(speed, approachGain * Mathf.Max(0f, d - stopDistance));
            }
            else
            {
                dir = -toRobot / d;
            }

            crate.Steer(dir * speed, steerGain, tint);
        }
    }

    // ------------------------------------------------------------ visuals (built in code, no assets)

    private void BuildVisuals()
    {
        GameObject a = new GameObject("Polarity Aura");
        a.transform.SetParent(transform, false);
        aura = a.AddComponent<SpriteRenderer>();
        aura.sprite = PolarityArt.Circle;
        PolarityArt.Style(aura, PolarityArt.OrderMark);

        GameObject w = new GameObject("Pulse Wave");
        w.transform.SetParent(transform, false);
        wave = w.AddComponent<SpriteRenderer>();
        wave.sprite = PolarityArt.Ring;
        PolarityArt.Style(wave, PolarityArt.OrderFx);
        wave.enabled = false;
    }

    // Sorting is read from the player's own sprites every frame (the glow and the ring are left out), so a player whose sorting order moves
    // around can never end up beneath the glow. With no player sprite found it keeps the default placement from PolarityArt.
    private void KeepGlowUnderPlayer()
    {
        if (aura == null) return;

        Transform root = player != null ? player.transform : transform;
        root.GetComponentsInChildren<SpriteRenderer>(false, sortScratch);

        bool found = false;
        int lowestLayerId = 0, lowestLayerValue = 0, lowestOrder = 0;
        for (int i = 0; i < sortScratch.Count; i++)
        {
            SpriteRenderer r = sortScratch[i];
            if (r == null || r == aura || r == wave || !r.enabled) continue;

            int layerValue = SortingLayer.GetLayerValueFromID(r.sortingLayerID);
            if (!found || layerValue < lowestLayerValue || (layerValue == lowestLayerValue && r.sortingOrder < lowestOrder))
            {
                found = true;
                lowestLayerId = r.sortingLayerID;
                lowestLayerValue = layerValue;
                lowestOrder = r.sortingOrder;
            }
        }
        sortScratch.Clear();

        if (!found) return;
        aura.sortingLayerID = lowestLayerId;
        aura.sortingOrder = lowestOrder - 1;
    }

    private void UpdateVisuals()
    {
        Vector2 origin = Origin;
        Color c = PolarityColors.For(Polarity);

        if (aura != null)
        {
            aura.transform.position = new Vector3(origin.x, origin.y, 0f);
            aura.transform.localScale = Vector3.one * (0.95f + 0.06f * Mathf.Sin(Time.time * 4f));
            Color ac = c; ac.a = cooldownLeft > 0f ? 0.18f : 0.34f;
            aura.color = ac;
        }

        if (wave != null)
        {
            if (pulseLeft > 0f)
            {
                float t = 1f - Mathf.Clamp01(pulseLeft / pulseDuration);
                // Repel rings travel outward, Attract rings travel inward, so the two are told apart at a glance.
                float k = Polarity == PolarityMode.Repel ? t : 1f - t;
                wave.enabled = true;
                wave.transform.position = new Vector3(origin.x, origin.y, 0f);
                wave.transform.localScale = Vector3.one * (2f * radius * Mathf.Lerp(0.12f, 1f, k));
                Color wc = c; wc.a = 0.65f * (1f - t * 0.6f);
                wave.color = wc;
            }
            else wave.enabled = false;
        }
    }
}
