using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Tilemaps;
using Ilumisoft.HealthSystem;

/// <summary>
/// TEMPORARY. Finds out why the electric floor does no damage. Nothing to attach: it starts by itself in Play mode.
///   1. About 5 seconds in, it takes one 5 HP test hit off a player and prints the health before and after.
///   2. Whenever what is under that player changes, it prints every tile and object there, and the scripts on them.
/// Delete this file once the floor works.
/// </summary>
public class ElectricProbe : MonoBehaviour
{
    private float nextLook;
    private float firstSeen = -1f;
    private bool tested;
    private string lastReport;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        GameObject go = new GameObject("Electric Probe (temporary)");
        DontDestroyOnLoad(go);
        go.AddComponent<ElectricProbe>();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextLook) return;
        nextLook = Time.unscaledTime + 0.5f;

        CoopHealth p = null;
        for (int n = 1; n <= TrapPlayers.MaxPlayers && p == null; n++)
        {
            CoopHealth candidate = CoopHealth.Get(n);
            if (candidate != null && candidate.IsAlive) p = candidate;
        }
        if (p == null) return;
        if (firstSeen < 0f) firstSeen = Time.unscaledTime;

        if (!tested && !TrapBase.Paused && Time.unscaledTime - firstSeen >= 5f) TestHit(p);
        Report(p);
    }

    private void TestHit(CoopHealth p)
    {
        tested = true;
        HealthComponent health = p.GetComponentInChildren<HealthComponent>();
        float before = health != null ? health.CurrentHealth : -1f;
        p.ApplyDamage(5f);
        float after = health != null ? health.CurrentHealth : -1f;

        Debug.Log("ElectricProbe TEST HIT on Player " + p.PlayerNumber + ": health " + before + " -> " + after +
                  (health != null ? " (" + health.GetType().Name + ")" : " (no HealthComponent found on the player)"), p);
    }

    private void Report(CoopHealth p)
    {
        FloorManager floor = TrapFloor.Manager;
        Vector2 feet = floor != null ? (Vector2)floor.HazardPointOf(p) : (Vector2)TrapPlayers.BoundsOf(p).center;
        HashSet<string> lines = new HashSet<string>();

        foreach (Tilemap map in FindObjectsByType<Tilemap>(FindObjectsSortMode.None))
        {
            Vector3Int cell = map.WorldToCell(feet);
            cell.z = 0;
            TileBase tile = map.GetTile(cell);
            if (tile == null) continue;

            Sprite sprite = map.GetSprite(cell);
            lines.Add("TILE on '" + map.name + "': " + tile.name + " (" + tile.GetType().Name + ", sprite " +
                      (sprite != null ? sprite.name : "none") + ") | scripts: " + Scripts(map.transform));
        }

        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r is TilemapRenderer || !r.enabled || r.transform.IsChildOf(p.transform)) continue;

            Bounds b = r.bounds;
            if (feet.x < b.min.x || feet.x > b.max.x || feet.y < b.min.y || feet.y > b.max.y) continue;
            if (b.size.x > 4f || b.size.y > 4f) continue;   // backgrounds and other big things

            Transform t = r.transform;
            string name = t.parent != null ? t.parent.name + "/" + t.name : t.name;
            lines.Add("OBJECT " + name + " | scripts: " + Scripts(t));
        }

        StringBuilder report = new StringBuilder("ElectricProbe under Player " + p.PlayerNumber);
        report.Append(" | ElectricFloor scripts in scene: ").Append(FindObjectsByType<ElectricFloor>(FindObjectsSortMode.None).Length);
        report.Append(" | paused: ").Append(TrapBase.Paused);
        report.Append(" | counts: ").Append(CoopRules.Counts(p.PlayerNumber));
        report.Append(" | airborne: ").Append(p.Airborne);
        foreach (string line in lines) report.Append('\n').Append(line);

        string text = report.ToString();
        if (text == lastReport) return;
        lastReport = text;
        Debug.Log(text, p);
    }

    private static string Scripts(Transform from)
    {
        List<string> names = new List<string>();
        for (Transform t = from; t != null; t = t.parent)
        {
            foreach (MonoBehaviour script in t.GetComponents<MonoBehaviour>())
            {
                names.Add(script != null ? script.GetType().Name : "MISSING SCRIPT");
            }
        }
        if (from.GetComponentInParent<Animator>() != null) names.Add("Animator");
        return names.Count == 0 ? "none" : string.Join(", ", names);
    }
}
