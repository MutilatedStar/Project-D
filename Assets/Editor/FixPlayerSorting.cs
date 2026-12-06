using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Goes in Assets/Editor. Restores the sorting layers the Puzzle scene refers to
// and makes the player draw above the environment. Safe to run more than once.
public static class FixPlayerSorting
{
    const int PlayerLayerId = 714069359;
    const int PlayerOrder = 100;

    // Back to front. The IDs come from Puzzle.unity. The names are placeholders
    // and can be renamed later without breaking anything that uses the ID.
    static readonly (int id, string name)[] Layers =
    {
        (-1869315837, "Background"),
        (-44025399,   "Middleground"),
        (-105541197,  "Foreground"),
        (-360749919,  "Doors"),
        (714069359,   "Walls and Player"),
    };

    [MenuItem("Tools/Fix Player Under Environment")]
    static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Stop Play mode first, then run the fix again.");
            return;
        }

        RestoreSortingLayers();
        FixPlayers();
    }

    static void RestoreSortingLayers()
    {
        var tagManager = new SerializedObject(
            AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty list = tagManager.FindProperty("m_SortingLayers");

        var ids = new HashSet<int>();
        var names = new HashSet<string>();
        for (int i = 0; i < list.arraySize; i++)
        {
            SerializedProperty item = list.GetArrayElementAtIndex(i);
            ids.Add(unchecked((int)item.FindPropertyRelative("uniqueID").longValue));
            names.Add(item.FindPropertyRelative("name").stringValue);
        }

        int added = 0;
        foreach (var layer in Layers)
        {
            if (ids.Contains(layer.id)) continue;

            string layerName = names.Contains(layer.name) ? layer.name + " (restored)" : layer.name;
            int index = list.arraySize;
            list.InsertArrayElementAtIndex(index);
            SerializedProperty item = list.GetArrayElementAtIndex(index);
            item.FindPropertyRelative("name").stringValue = layerName;
            item.FindPropertyRelative("uniqueID").longValue = unchecked((uint)layer.id);
            added++;
            Debug.Log($"Added sorting layer '{layerName}' (ID {layer.id}).");
        }

        tagManager.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
        Debug.Log($"Sorting layers: {added} were missing and have been added.");

        foreach (var layer in Layers)
            if (!SortingLayer.IsValid(layer.id))
                Debug.LogWarning($"Unity does not see sorting layer ID {layer.id} yet. " +
                                 "Restart Unity and run the fix once more.");
    }

    static void FixPlayers()
    {
        Scene scene = SceneManager.GetActiveScene();

        // Found by script, because the camera is also named 'Player 1'.
        var players = new HashSet<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (MonoBehaviour script in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (script != null && script.GetType().Name == "PlayerInputSource")
                    players.Add(script.gameObject);

        if (players.Count == 0)
        {
            Debug.LogWarning("No player found. Open the Puzzle scene and run the fix again.");
            return;
        }

        foreach (GameObject player in players)
        {
            Transform t = player.transform;
            Undo.RecordObject(t, "Fix player sorting");
            Vector3 p = t.position;
            t.position = new Vector3(p.x, p.y, 0f);
            t.rotation = Quaternion.identity;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);

            // A Sorting Group sorts the player and all its child sprites as one.
            SortingGroup group = player.GetComponent<SortingGroup>();
            if (group == null) group = Undo.AddComponent<SortingGroup>(player);
            Undo.RecordObject(group, "Fix player sorting");
            group.sortingLayerID = PlayerLayerId;
            group.sortingOrder = PlayerOrder;
            PrefabUtility.RecordPrefabInstancePropertyModifications(group);

            Debug.Log($"'{player.name}': Z set to 0, rotation cleared, Sorting Group order {PlayerOrder}.", player);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("Done. Save the scene (Ctrl+S), then press Play.");
    }
}
