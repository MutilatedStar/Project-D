#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// DIAGNOSTIC. Finds out why painted tiles (water, lava, torches...) disappear. Editor only; delete this file when you are done.
///
///   Polarity Shift > Report Tilemaps          prints one line per tilemap name to the Console. Run it in Edit mode BEFORE pressing Play and
///                                             again AFTER pressing Stop: if the numbers differ, the scene itself was changed.
///   Pressing Play                             prints the same report 0, 1 and 5 seconds after the scene loads.
///
/// How to read a line:   tiles    how many tiles are painted (a drop means tiles were really removed)
///                       active   tilemap objects switched on (a drop means something deactivated them)
///                       drawn    renderers that are enabled and not force-hidden (a drop means they are hidden, not deleted)
/// </summary>
public static class TilemapReport
{
    private class Group
    {
        public int maps, active, drawn, tiles;
        public readonly HashSet<string> layers = new HashSet<string>();
        public readonly HashSet<int> orders = new HashSet<int>();
        public readonly HashSet<string> materials = new HashSet<string>();
    }

    [MenuItem("Polarity Shift/Report Tilemaps")]
    private static void MenuReport()
    {
        Debug.Log("[TilemapReport] " + (Application.isPlaying ? "PLAYING" : "EDIT MODE") + "\n" + Build());
    }

    public static string Build()
    {
        StringBuilder sb = new StringBuilder();
        Tilemap[] maps = Object.FindObjectsByType<Tilemap>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        SortedDictionary<string, Group> groups = new SortedDictionary<string, Group>();

        for (int i = 0; i < maps.Length; i++)
        {
            Tilemap map = maps[i];
            if (map == null) continue;

            Group g;
            if (!groups.TryGetValue(map.name, out g))
            {
                g = new Group();
                groups[map.name] = g;
            }

            g.maps++;
            g.tiles += map.GetUsedTilesCount();
            if (map.gameObject.activeInHierarchy) g.active++;

            TilemapRenderer r = map.GetComponent<TilemapRenderer>();
            if (r != null)
            {
                if (r.enabled && !r.forceRenderingOff && map.gameObject.activeInHierarchy) g.drawn++;
                g.layers.Add(SortingLayer.IDToName(r.sortingLayerID));
                g.orders.Add(r.sortingOrder);
                g.materials.Add(r.sharedMaterial != null ? r.sharedMaterial.name : "NONE");
            }
        }

        sb.AppendLine("Tilemaps in the open scenes: " + maps.Length);
        foreach (KeyValuePair<string, Group> pair in groups)
        {
            Group g = pair.Value;
            sb.AppendLine("  " + pair.Key + "   x" + g.maps + "   tiles " + g.tiles + "   active " + g.active + "/" + g.maps + "   drawn " + g.drawn + "/" + g.maps
                          + "   layer " + string.Join(",", new List<string>(g.layers).ToArray())
                          + "   order " + string.Join(",", Ints(g.orders))
                          + "   material " + string.Join(",", new List<string>(g.materials).ToArray()));
        }

        sb.AppendLine("Root objects:");
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                sb.AppendLine("  [" + scene.name + "] " + roots[i].name + (roots[i].activeSelf ? "" : "   (INACTIVE)"));
            }
        }

        sb.AppendLine("Cameras:");
        Camera[] cams = Camera.allCameras;
        for (int i = 0; i < cams.Length; i++)
        {
            sb.AppendLine("  " + cams[i].name + "   cullingMask " + cams[i].cullingMask + "   ortho size " + cams[i].orthographicSize);
        }

        return sb.ToString();
    }

    private static string[] Ints(HashSet<int> set)
    {
        List<string> list = new List<string>();
        foreach (int v in set) list.Add(v.ToString());
        return list.ToArray();
    }
}

/// <summary>Prints the report after the scene loads while the game runs (see TilemapReport).</summary>
public class TilemapReportAtPlay : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        GameObject go = new GameObject("TilemapReport (temporary)");
        go.AddComponent<TilemapReportAtPlay>();
    }

    private IEnumerator Start()
    {
        Debug.Log("[TilemapReport] PLAY, 0 s after the scene loaded\n" + TilemapReport.Build());
        yield return new WaitForSecondsRealtime(1f);
        Debug.Log("[TilemapReport] PLAY, 1 s\n" + TilemapReport.Build());
        yield return new WaitForSecondsRealtime(4f);
        Debug.Log("[TilemapReport] PLAY, 5 s\n" + TilemapReport.Build());
    }
}
#endif
