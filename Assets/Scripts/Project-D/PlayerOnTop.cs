using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Put in Assets/Scripts, NOT in an Editor folder. Nothing to attach: it starts
// by itself on Play. It keeps every player on the front-most sorting layer, and
// in the editor writes what is drawn around the player to PlayerSortingReport.txt.
[DefaultExecutionOrder(32000)] // run after the scripts that set up the room
public class PlayerOnTop : MonoBehaviour
{
    const int FrontOrder = 32000;
    const float ScanSeconds = 0.5f;
    const float ReportSeconds = 2f;

    readonly List<GameObject> players = new List<GameObject>();
    readonly Dictionary<GameObject, string> startState = new Dictionary<GameObject, string>();
    float nextScan;
    float nextReport;
    int changedByOthers;
    bool announced;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var host = new GameObject("PlayerOnTop");
        DontDestroyOnLoad(host);
        host.AddComponent<PlayerOnTop>();
    }

    void Start()
    {
        nextReport = Time.unscaledTime + ReportSeconds;
    }

    void LateUpdate()
    {
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + ScanSeconds;
            FindPlayers();
        }

        SortingLayer[] layers = SortingLayer.layers;
        int front = layers[layers.Length - 1].id;

        foreach (GameObject player in players)
        {
            if (player == null) continue;

            SortingGroup group = player.GetComponent<SortingGroup>();
            bool firstTime = !startState.ContainsKey(player);
            if (firstTime)
                startState[player] = group == null
                    ? "no Sorting Group"
                    : $"Sorting Group on {LayerText(group.sortingLayerID)}, order {group.sortingOrder}, enabled {group.enabled}";
            else if (group == null || !group.enabled || group.sortingLayerID != front || group.sortingOrder != FrontOrder)
                changedByOthers++;

            if (group == null) group = player.AddComponent<SortingGroup>();
            group.enabled = true;
            group.sortingLayerID = front;
            group.sortingOrder = FrontOrder;

            Vector3 p = player.transform.position;
            if (p.z != 0f) player.transform.position = new Vector3(p.x, p.y, 0f);
        }

        if (Application.isEditor && Time.unscaledTime >= nextReport)
        {
            nextReport = Time.unscaledTime + ReportSeconds;
            WriteReport();
        }
    }

    void FindPlayers()
    {
        players.Clear();
        foreach (GameObject root in Roots())
            foreach (PlayerInputSource source in root.GetComponentsInChildren<PlayerInputSource>())
                players.Add(source.gameObject);
    }

    static IEnumerable<GameObject> Roots()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            foreach (GameObject root in scene.GetRootGameObjects())
                yield return root;
        }
    }

    // Overwritten every few seconds, so it shows the moment before Play was stopped.
    void WriteReport()
    {
        var text = new StringBuilder();
        text.AppendLine($"Scene: {SceneManager.GetActiveScene().name}");
        text.AppendLine("Sorting layers, back to front:");
        foreach (SortingLayer layer in SortingLayer.layers)
            text.AppendLine($"  {layer.name} ({layer.id})");
        text.AppendLine($"Players found: {players.Count}. Times something else changed a player's group: {changedByOthers}");

        var renderers = new List<Renderer>();
        foreach (GameObject root in Roots())
            renderers.AddRange(root.GetComponentsInChildren<Renderer>());

        foreach (GameObject player in players)
        {
            if (player == null) continue;

            text.AppendLine();
            text.AppendLine($"PLAYER {PathOf(player.transform)} at {player.transform.position}. At start: {startState[player]}");

            foreach (SortingGroup parent in player.GetComponentsInParent<SortingGroup>())
                if (parent.gameObject != player)
                    text.AppendLine($"  Inside parent Sorting Group {PathOf(parent.transform)}: {LayerText(parent.sortingLayerID)}, order {parent.sortingOrder}");

            var area = new Bounds(player.transform.position, Vector3.one);
            text.AppendLine(" Player's own renderers:");
            foreach (Renderer r in player.GetComponentsInChildren<Renderer>(true))
            {
                text.AppendLine("  " + Describe(r));
                if (r.enabled && r.gameObject.activeInHierarchy) area.Encapsulate(r.bounds);
            }

            text.AppendLine(" Other renderers overlapping the player:");
            foreach (Renderer r in renderers)
            {
                if (r == null || !r.enabled || r.transform.IsChildOf(player.transform)) continue;
                Bounds b = r.bounds;
                if (b.max.x < area.min.x || b.min.x > area.max.x ||
                    b.max.y < area.min.y || b.min.y > area.max.y) continue;
                text.AppendLine("  " + Describe(r));
            }
        }

        string file = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "PlayerSortingReport.txt"));
        File.WriteAllText(file, text.ToString());

        if (!announced)
        {
            announced = true;
            Debug.Log($"[PlayerOnTop] Running. Report file: {file}");
        }
    }

    static string Describe(Renderer r)
    {
        Material m = r.sharedMaterial;
        string material = m == null ? "no material" : $"{m.shader.name}, queue {m.renderQueue}";
        return $"{PathOf(r.transform)} [{r.GetType().Name}] {LayerText(r.sortingLayerID)}, order {r.sortingOrder}, " +
               $"z {r.bounds.center.z:0.00}, enabled {r.enabled}, {material}";
    }

    static string LayerText(int id)
    {
        return SortingLayer.IsValid(id) ? $"layer '{SortingLayer.IDToName(id)}'" : $"MISSING layer {id}";
    }

    static string PathOf(Transform t)
    {
        string path = t.name;
        for (Transform p = t.parent; p != null; p = p.parent)
            path = p.name + "/" + path;
        return path;
    }
}
