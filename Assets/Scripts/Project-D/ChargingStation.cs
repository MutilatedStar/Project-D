using UnityEngine;
using Ilumisoft.HealthSystem;

/// <summary>
/// A charging station. While the robot stands on it, it recharges health at Heal Per Second (a fraction of max health per second) until its
/// Capacity (a fraction of max health in total) is used up. The capacity is deliberately limited so health stays something to manage, not a free refill.
/// A new room attempt builds a fresh, full station.
/// </summary>
public class ChargingStation : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float radius = 0.7f;
    [SerializeField, Min(0f)] private float healPerSecond = 0.12f;
    [SerializeField, Min(0f)] private float capacity = 0.45f;

    private float remaining;
    private SpriteRenderer fill;
    private SpriteRenderer plate;
    private bool palette;

    public float Remaining01 { get { return capacity <= 0f ? 0f : Mathf.Clamp01(remaining / capacity); } }

    private void Awake()
    {
        remaining = capacity;
        Vector2 p = transform.position;
        plate = PolarityArt.Make(transform, "Charger Plate", PolarityArt.Square, new Color(0.14f, 0.20f, 0.20f, 1f), PolarityArt.OrderPad, p, new Vector2(0.9f, 0.9f));
        PolarityTileSet t = PolarityArt.Tiles;
        if (t != null && t.charger != null)
        {
            palette = true;
            fill = PolarityArt.Make(transform, "Charger", t.charger, Color.white, PolarityArt.OrderPad + 1, p, new Vector2(0.8f, 0.8f));
        }
        else
        {
            fill = PolarityArt.Make(transform, "Charger Fill", PolarityArt.Square, PolarityColors.Good, PolarityArt.OrderPad + 1, p, new Vector2(0.6f, 0.6f));
            PolarityArt.Make(transform, "Charger Bolt A", PolarityArt.Square, new Color(0.05f, 0.10f, 0.08f, 1f), PolarityArt.OrderPad + 2, p + new Vector2(0f, 0.04f), new Vector2(0.12f, 0.36f));
            PolarityArt.Make(transform, "Charger Bolt B", PolarityArt.Square, new Color(0.05f, 0.10f, 0.08f, 1f), PolarityArt.OrderPad + 2, p, new Vector2(0.36f, 0.12f));
        }
    }

    private void FixedUpdate()
    {
        if (remaining <= 0f) return;

        for (int i = 0; i < CoopHealth.Players.Count; i++)
        {
            CoopHealth p = CoopHealth.Players[i];
            if (p == null || !p.IsAlive || p.CurrentHealth >= p.MaxHealth) continue;
            if (Vector2.Distance(PolarityPlayer.Center(p), transform.position) > radius) continue;

            float give = Mathf.Min(healPerSecond * Time.fixedDeltaTime, remaining);
            remaining -= give;
            p.AddHealth(Mathf.Max(p.MaxHealth, 1f) * give);
            return;
        }
    }

    private void Update()
    {
        // the battery drains and dims as the station's charge is used up
        Color c = palette ? Color.white : PolarityColors.Good;
        c.a = Mathf.Lerp(0.25f, 1f, Remaining01);
        fill.color = c;
        if (!palette) fill.transform.localScale = new Vector3(0.6f, 0.6f, 1f) * Mathf.Lerp(0.55f, 1f, Remaining01);
    }
}
