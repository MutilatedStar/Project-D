using UnityEngine;
using Ilumisoft.HealthSystem;

/// <summary>
/// An energy core. Touch it (the robot's centre within Pickup Radius) and it is collected once: it recharges the robot (Heal Fraction of max health),
/// adds to the room's core counter (the exit hatch and the HUD read it), and scores points scaled by the difficulty.
/// It only exists inside a room's contents, so restarting the room (which rebuilds the contents) makes it collectable again.
/// </summary>
public class EnergyCore : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float pickupRadius = 0.6f;
    [Tooltip("Fraction of the robot's max health a core restores.")]
    [SerializeField, Range(0f, 1f)] private float healFraction = 0.5f;
    [SerializeField, Min(0)] private int basePoints = 100;

    public bool Collected { get; private set; }

    private SpriteRenderer body, halo;
    private Vector2 home;

    private void Awake()
    {
        home = transform.position;
        halo = PolarityArt.Make(transform, "Core Halo", PolarityArt.Circle, new Color(PolarityColors.Core.r, PolarityColors.Core.g, PolarityColors.Core.b, 0.35f), PolarityArt.OrderItem, home, new Vector2(0.95f, 0.95f));
        PolarityTileSet t = PolarityArt.Tiles;
        if (t != null && t.core != null) body = PolarityArt.Make(transform, "Core", t.core, Color.white, PolarityArt.OrderItem + 1, home, new Vector2(0.7f, 0.7f));
        else body = PolarityArt.Make(transform, "Core", PolarityArt.Circle, PolarityColors.Core, PolarityArt.OrderItem + 1, home, new Vector2(0.45f, 0.45f));
    }

    private void Update()
    {
        if (Collected) return;

        float t = Time.time;
        Vector2 bob = home + new Vector2(0f, 0.06f * Mathf.Sin(t * 3f));
        body.transform.position = new Vector3(bob.x, bob.y, 0f);
        halo.transform.localScale = Vector3.one * (0.85f + 0.12f * Mathf.Sin(t * 5f));

        for (int i = 0; i < CoopHealth.Players.Count; i++)
        {
            CoopHealth p = CoopHealth.Players[i];
            if (p == null || !p.IsAlive) continue;
            if (Vector2.Distance(PolarityPlayer.Center(p), home) <= pickupRadius) { Collect(p); return; }
        }
    }

    private void Collect(CoopHealth player)
    {
        Collected = true;
        body.enabled = false;
        halo.enabled = false;

        PolarityRun.AddCore();
        player.AddHealth(Mathf.Max(player.MaxHealth, 1f) * healFraction);
        CoopScore.Add(Mathf.RoundToInt(basePoints * DifficultyRules.ScoreScale), player.PlayerNumber);
        PolarityHud.Toast("ENERGY CORE COLLECTED");
    }
}
