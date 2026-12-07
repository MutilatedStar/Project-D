#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Makes LEVEL SELECT work without any manual steps. Editor only (this whole file is stripped from builds).
///
/// Level Select (and the main menu's room count) read Assets/Resources/StageCatalog.asset, and Mainmenu / LevelSelect / Puzzle must
/// be in the Build Settings scene list, or the buttons have nothing to load. This checks both every time Unity reloads scripts
/// and fixes whatever is missing:
///   - adds Mainmenu, LevelSelect and Puzzle to the Build Settings scene list (nothing else in the list is touched or reordered)
///   - builds Assets/Resources/StageCatalog.asset from the Stage Definition objects in the Puzzle scene, if the asset is missing
///
/// Menu items (Polarity Shift > ...) do the same on demand. "Rebuild Stage Catalog" is also what to run after you add, remove or
/// rename a room in the Puzzle scene.
/// </summary>
[InitializeOnLoad]
public static class PolarityShiftSetup
{
    private static readonly string[] RequiredScenes = { "Mainmenu", "LevelSelect", "Puzzle" };
    private const string PuzzleSceneName = "Puzzle";
    private const string CatalogFolder = "Assets/Resources";
    private const string CatalogPath = "Assets/Resources/StageCatalog.asset";

    static PolarityShiftSetup()
    {
        EditorApplication.delayCall += AutoRun;
    }

    private static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;

        EnsureBuildScenes(false);
        if (StageCatalog.Load() == null) RebuildCatalog(false);
    }

    [MenuItem("Polarity Shift/Add Scenes To Build Settings")]
    private static void MenuBuildSettings()
    {
        EnsureBuildScenes(true);
    }

    [MenuItem("Polarity Shift/Rebuild Stage Catalog From Puzzle Scene")]
    private static void MenuCatalog()
    {
        RebuildCatalog(true);
    }

    private static string FindScenePath(string sceneName)
    {
        string[] guids = AssetDatabase.FindAssets("t:Scene " + sceneName);
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (!path.StartsWith("Assets/")) continue;
            string file = System.IO.Path.GetFileNameWithoutExtension(path);
            if (string.Equals(file, sceneName, System.StringComparison.OrdinalIgnoreCase)) return path;
        }
        return null;
    }

    private static void EnsureBuildScenes(bool verbose)
    {
        List<EditorBuildSettingsScene> list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        bool changed = false;

        for (int i = 0; i < RequiredScenes.Length; i++)
        {
            string path = FindScenePath(RequiredScenes[i]);
            if (path == null)
            {
                if (verbose) Debug.LogWarning("Polarity Shift: no scene called '" + RequiredScenes[i] + "' was found in the project.");
                continue;
            }

            int index = list.FindIndex(s => s.path == path);
            if (index < 0)
            {
                list.Add(new EditorBuildSettingsScene(path, true));
                changed = true;
            }
            else if (!list[index].enabled)
            {
                list[index].enabled = true;
                changed = true;
            }
        }

        if (changed)
        {
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("Polarity Shift: Mainmenu, LevelSelect and Puzzle are now in the Build Settings scene list.");
        }
        else if (verbose)
        {
            Debug.Log("Polarity Shift: Mainmenu, LevelSelect and Puzzle are already in the Build Settings scene list.");
        }
    }

    private static void RebuildCatalog(bool verbose)
    {
        string puzzlePath = FindScenePath(PuzzleSceneName);
        if (puzzlePath == null)
        {
            if (verbose) Debug.LogWarning("Polarity Shift: the Puzzle scene was not found, so the stage catalog was not built.");
            return;
        }

        Scene scene = SceneManager.GetSceneByPath(puzzlePath);
        bool openedHere = false;
        if (!scene.isLoaded)
        {
            scene = EditorSceneManager.OpenScene(puzzlePath, OpenSceneMode.Additive);
            openedHere = true;
        }

        List<StageDefinition> defs = new List<StageDefinition>();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            defs.AddRange(roots[i].GetComponentsInChildren<StageDefinition>(true));
        }

        if (defs.Count == 0)
        {
            if (verbose) Debug.LogWarning("Polarity Shift: the Puzzle scene has no Stage Definition objects, so the stage catalog was left alone.");
            if (openedHere) EditorSceneManager.CloseScene(scene, true);
            return;
        }

        StageCatalog catalog = AssetDatabase.LoadAssetAtPath<StageCatalog>(CatalogPath);
        if (catalog == null)
        {
            if (!AssetDatabase.IsValidFolder(CatalogFolder)) AssetDatabase.CreateFolder("Assets", "Resources");
            catalog = ScriptableObject.CreateInstance<StageCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }

        catalog.stageScene = PuzzleSceneName;
        catalog.stages = new List<StageCatalog.Entry>();
        for (int i = 0; i < defs.Count; i++)
        {
            StageDefinition d = defs[i];
            StageCatalog.Entry entry = new StageCatalog.Entry();
            entry.id = d.Id;
            entry.displayName = d.Title;
            entry.mode = d.mode;
            entry.order = d.order;
            entry.thumbnail = d.thumbnail;
            entry.description = d.description;
            catalog.stages.Add(entry);
        }

        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        if (openedHere) EditorSceneManager.CloseScene(scene, true);

        Debug.Log("Polarity Shift: stage catalog built with " + defs.Count + " rooms (" + CatalogPath + ").");
    }
}
#endif
