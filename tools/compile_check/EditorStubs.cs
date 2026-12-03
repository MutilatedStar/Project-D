using System;
using System.Collections.Generic;
namespace UnityEngine
{
    public struct Vector3Int { public int x, y, z; public Vector3Int(int x, int y, int z) { this.x = x; this.y = y; this.z = z; } }
    public class Grid : Behaviour { public Vector3 cellSize; }
}
namespace UnityEngine.Tilemaps
{
    public class TileBase : UnityEngine.ScriptableObject {}
    public class Tilemap : UnityEngine.Behaviour { public void SetTile(UnityEngine.Vector3Int p, TileBase t) {} public void ClearAllTiles() {} public void CompressBounds() {} }
}
namespace UnityEditor
{
    [AttributeUsage(AttributeTargets.Method)] public class MenuItemAttribute : Attribute { public MenuItemAttribute(string s) {} }
    public static class Undo { public static void RegisterCreatedObjectUndo(UnityEngine.Object o, string n) {} public static void DestroyObjectImmediate(UnityEngine.Object o) {} public static T AddComponent<T>(UnityEngine.GameObject g) where T : UnityEngine.Component { return null; } }
    public static class EditorUtility { public static bool DisplayDialog(string a, string b, string c, string d) { return true; } public static bool DisplayDialog(string a, string b, string c) { return true; } public static void SetDirty(UnityEngine.Object o) {} }
    public class SerializedProperty { public int intValue; public string stringValue; }
    public class SerializedObject { public SerializedObject(UnityEngine.Object o) {} public SerializedProperty FindProperty(string n) { return null; } public bool ApplyModifiedProperties() { return true; } }
    public class EditorBuildSettingsScene { public string path; public EditorBuildSettingsScene(string p, bool e) {} }
    public static class EditorBuildSettings { public static EditorBuildSettingsScene[] scenes; }
    public static class AssetDatabase { public static string[] FindAssets(string f) { return null; } public static string GUIDToAssetPath(string g) { return null; } public static T LoadAssetAtPath<T>(string p) where T : UnityEngine.Object { return null; } }
    public static class GameObjectUtility { public static int GetMonoBehavioursWithMissingScriptCount(UnityEngine.GameObject g) { return 0; } }
}
namespace UnityEditor.SceneManagement { public static class EditorSceneManager { public static bool MarkSceneDirty(UnityEngine.SceneManagement.Scene s) { return true; } public static bool SaveScene(UnityEngine.SceneManagement.Scene s) { return true; } } }
