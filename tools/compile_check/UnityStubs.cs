// Minimal stand-ins for the Unity / project APIs the new Polarity scripts call. SYNTAX + TYPE CHECK ONLY (written from the real signatures I read in the project; Unity APIs from memory).
using System;
using System.Collections;
using System.Collections.Generic;
namespace UnityEngine
{
    public class Object { public string name; public static T[] FindObjectsOfTypeAll<T>() where T : Object { return null; } public HideFlags hideFlags; public static void Destroy(Object o) {} public static T FindObjectOfType<T>() where T : Object { return null; } public static T FindFirstObjectByType<T>() where T : Object { return null; } public static implicit operator bool(Object o) { return !ReferenceEquals(o, null); } public int GetInstanceID() { return 0; } }
    public enum HideFlags { None = 0, HideAndDontSave = 61 }
    public class Component : Object { public Transform transform; public GameObject gameObject; public T GetComponent<T>() { return default(T); } public T GetComponentInChildren<T>() { return default(T); } public T GetComponentInChildren<T>(bool inc) { return default(T); } public T GetComponentInParent<T>() { return default(T); } public T[] GetComponentsInChildren<T>(bool inc) { return null; } public T[] GetComponents<T>() { return null; } }
    public class Behaviour : Component { public bool enabled; }
    public class MonoBehaviour : Behaviour { public Coroutine StartCoroutine(IEnumerator r) { return null; } public void StopCoroutine(Coroutine c) {} }
    public class Coroutine {}
    public class GameObject : Object { public Transform transform; public GameObject(string n) {} public GameObject(string n, params Type[] t) {} public GameObject() {} public T AddComponent<T>() where T : Component { return null; } public T GetComponent<T>() { return default(T); } public void SetActive(bool b) {} public bool activeSelf; public int layer; public UnityEngine.SceneManagement.Scene scene; }
    public class Transform : Component { public Vector3 localPosition; public Vector3 position; public Quaternion rotation; public Vector3 localScale; public void SetParent(Transform p, bool w) {} public Transform Find(string n) { return null; } public bool IsChildOf(Transform p) { return false; } public Transform parent; public int childCount; public Transform GetChild(int i) { return null; } public static Transform operator +(Transform a, Transform b) { return a; } }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } public static Vector2 zero, one, up, down, left, right;
        public static Vector2 operator +(Vector2 a, Vector2 b) { return a; } public static Vector2 operator -(Vector2 a, Vector2 b) { return a; } public static Vector2 operator -(Vector2 a) { return a; } public static Vector2 operator *(Vector2 a, float f) { return a; } public static Vector2 operator /(Vector2 a, float f) { return a; }
        public float magnitude { get { return 0; } } public Vector2 normalized { get { return this; } } public static float Distance(Vector2 a, Vector2 b) { return 0; }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0); } public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); } }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } public static Vector3 one, zero;
        public static Vector3 operator +(Vector3 a, Vector3 b) { return a; } public static Vector3 operator *(Vector3 a, float f) { return a; } }
    public struct Quaternion { public static Quaternion Euler(float x, float y, float z) { return default(Quaternion); } }
    public struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; } public Color(float r, float g, float b) { this.r = r; this.g = g; this.b = b; a = 1; } public static Color white, clear;
        public static Color Lerp(Color a, Color b, float t) { return a; } }
    public struct Rect { public Rect(float a, float b, float c, float d) {} }
    public static class Mathf { public static int Max(int a, int b, int c) { return a; } public const float Rad2Deg = 57.29578f; public static float Clamp01(float f) { return f < 0 ? 0 : f > 1 ? 1 : f; } public static float Clamp(float v, float a, float b) { return v < a ? a : v > b ? b : v; } public static int Clamp(int v, int a, int b) { return v < a ? a : v > b ? b : v; } public static float Max(float a, float b) { return a > b ? a : b; } public static int Max(int a, int b) { return a > b ? a : b; } public static float Min(float a, float b) { return a < b ? a : b; } public static float Abs(float a) { return a; } public static float Pow(float a, float b) { return a; } public static float Sin(float f) { return f; } public static float Sqrt(float f) { return f; } public static float Atan2(float a, float b) { return a; } public static float Lerp(float a, float b, float t) { return a; } public static float MoveTowards(float a, float b, float d) { return a; } public static float Repeat(float t, float l) { return t; } public static float PerlinNoise(float x, float y) { return x; } public static int RoundToInt(float f) { return 0; } public static int FloorToInt(float f) { return 0; } }
    public static class Time { public static float time, deltaTime, unscaledDeltaTime, unscaledTime, fixedDeltaTime, timeScale; public static int frameCount; }
    public static class Debug { public static void LogWarning(object o) {} public static void LogWarning(object o, Object c) {} public static void Log(object o) {} }
    public enum TextureFormat { RGBA32 } public enum FilterMode { Point, Bilinear } public enum TextureWrapMode { Clamp }
    public class Texture2D : Object { public FilterMode filterMode; public TextureWrapMode wrapMode; public Texture2D(int w, int h, TextureFormat f, bool m) {} public void SetPixel(int x, int y, Color c) {} public void Apply() {} }
    public class Sprite : Object { public Bounds bounds; public static Sprite Create(Texture2D t, Rect r, Vector2 p, float ppu) { return null; } }
    public class Renderer : Component { public int sortingOrder, sortingLayerID; public bool enabled; public Material sharedMaterial; }
    public enum SpriteMaskInteraction { None, VisibleInsideMask } public class SpriteRenderer : Renderer { public Sprite sprite; public Color color; public SpriteMaskInteraction maskInteraction; }
    public enum RigidbodyType2D { Dynamic, Static } [Flags] public enum RigidbodyConstraints2D { FreezeRotation = 4 } public enum RigidbodyInterpolation2D { Interpolate } public enum CollisionDetectionMode2D { Continuous } public enum RigidbodySleepMode2D { NeverSleep } public enum ForceMode2D { Force }
    public class Rigidbody2D : Component { public RigidbodyType2D bodyType; public float gravityScale, mass, drag, linearDamping; public RigidbodyConstraints2D constraints; public RigidbodyInterpolation2D interpolation; public CollisionDetectionMode2D collisionDetectionMode; public RigidbodySleepMode2D sleepMode; public Vector2 position, velocity, linearVelocity; public void AddForce(Vector2 f, ForceMode2D m) {} }
    public class PhysicsMaterial2D : Object { public PhysicsMaterial2D(string n) {} public float friction, bounciness; }
    public struct Bounds { public Vector3 center; public Vector3 size; }
    public class Collider2D : Component { public enum CompositeOperation { None, Merge } public CompositeOperation compositeOperation; public bool usedByComposite; public PhysicsMaterial2D sharedMaterial; public Bounds bounds; public new bool enabled; public bool isTrigger; }
    public class BoxCollider2D : Collider2D { public Vector2 size; }
    public class PolygonCollider2D : Collider2D { public Vector2[] points; }
    public class CompositeCollider2D : Collider2D { public enum GeometryType { Outlines, Polygons } public GeometryType geometryType; public void GenerateGeometry() {} }
    public struct ContactFilter2D { public bool useTriggers; }
    public struct RaycastHit2D { public Collider2D collider; }
    public static class Physics2D { public static int Raycast(Vector2 o, Vector2 d, ContactFilter2D f, RaycastHit2D[] r, float dist) { return 0; } public static void SyncTransforms() {} }
    public enum KeyCode { Z, X, Backspace }
    public static class Input { public static bool GetKeyDown(KeyCode k) { return false; } public static bool GetMouseButtonDown(int b) { return false; } }
    public static class PlayerPrefs { public static float GetFloat(string k, float d) { return d; } public static int GetInt(string k, int d) { return d; } public static int GetInt(string k) { return 0; } public static void SetFloat(string k, float v) {} public static void SetInt(string k, int v) {} public static bool HasKey(string k) { return false; } public static void Save() {} }
    public static class AudioListener { public static float volume; }
    public static class Screen { public static bool fullScreen; }
    public static class Random { public static float value; }
    public class RectTransform : Transform { public Vector2 anchorMin, anchorMax, pivot, sizeDelta, anchoredPosition, offsetMin, offsetMax; }
    public class Canvas : Behaviour {}
    [AttributeUsage(AttributeTargets.All)] public class SerializeFieldAttribute : Attribute {} [AttributeUsage(AttributeTargets.All)] public class RangeAttribute : Attribute { public RangeAttribute(float a, float b) {} }
    [AttributeUsage(AttributeTargets.All)] public class MinAttribute : Attribute { public MinAttribute(float a) {} } [AttributeUsage(AttributeTargets.All)] public class HeaderAttribute : Attribute { public HeaderAttribute(string s) {} } [AttributeUsage(AttributeTargets.All)] public class TooltipAttribute : Attribute { public TooltipAttribute(string s) {} }
    [AttributeUsage(AttributeTargets.All)] public class DisallowMultipleComponentAttribute : Attribute {} [AttributeUsage(AttributeTargets.All)] public class RequireComponentAttribute : Attribute { public RequireComponentAttribute(Type t) {} } [AttributeUsage(AttributeTargets.All)] public class AddComponentMenuAttribute : Attribute { public AddComponentMenuAttribute(string s) {} }
    public enum RuntimeInitializeLoadType { SubsystemRegistration } [AttributeUsage(AttributeTargets.All)] public class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t) {} }
}
namespace UnityEngine.SceneManagement {
    public struct Scene { public string name; public bool IsValid() { return true; } public GameObject[] GetRootGameObjects() { return null; } public static bool operator ==(Scene a, Scene b) { return true; } public static bool operator !=(Scene a, Scene b) { return false; } public override bool Equals(object o) { return true; } public override int GetHashCode() { return 0; } }
    public static class SceneManager { public static Scene GetActiveScene() { return default(Scene); } }
}
namespace UnityEngine.UI { public class Image : UnityEngine.Behaviour { public UnityEngine.Color color; public UnityEngine.RectTransform rectTransform; } public class Button : UnityEngine.Behaviour { public UnityEngine.Events.UnityEvent onClick; } }
namespace UnityEngine.Events { public delegate void UnityAction(); public class UnityEvent { public void AddListener(UnityAction a) {} } }
namespace TMPro
{
    public enum TextAlignmentOptions { TopLeft, Center, BottomLeft, Top } public enum FontStyles { Normal, Bold } public enum TextOverflowModes { Overflow, Ellipsis }
    public class TextMeshProUGUI : UnityEngine.Behaviour { public string text; public UnityEngine.Color color; public UnityEngine.RectTransform rectTransform; public TextOverflowModes overflowMode; public float lineSpacing; }
}
namespace Ilumisoft.HealthSystem
{
    public class CoopHealth : UnityEngine.MonoBehaviour { public static readonly List<CoopHealth> Players = new List<CoopHealth>(); public int PlayerNumber { get { return 1; } } public bool IsAlive; public float MaxHealth, CurrentHealth; public void ApplyDamage(float d) {} public void AddHealth(float a) {} }
    public class HealthDrain : UnityEngine.MonoBehaviour { public bool DrainEnabled { get; set; } public void Configure(float a, float b, float c) {} }
}
public enum StageMode { Puzzle, Pvp }
public class StageDefinition : UnityEngine.MonoBehaviour { public string stageId, displayName, description; public UnityEngine.Transform player1Spawn, player2Spawn; public UnityEngine.Sprite thumbnail; public static StageDefinition Find(string id) { return null; } public StageMode mode; public int order; public string Id { get { return ""; } } public string Title { get { return ""; } } public static string MakeId(string t) { return t; } }
public static class StageSelection { public static string StageId = ""; public static bool HasSelection { get { return false; } } public static void Select(string id, StageMode m) {} public static void Clear() {} public static void RequestBrowse(StageMode m) {} }
public static class StageUi
{
    public static UnityEngine.Color Panel, Card, CardHot, Blue, Orange, Violet, Green, Red, Text, TextDim; public static UnityEngine.Sprite Rounded;
    public static UnityEngine.Canvas CreateCanvas(string n, int o) { return null; } public static void EnsureEventSystem() {} public static string ResolveScene(params string[] c) { return null; } public static void FadeAndLoad(UnityEngine.MonoBehaviour r, string s) {}
    public static UnityEngine.RectTransform Rect(string n, UnityEngine.Transform p) { return null; } public static void Stretch(UnityEngine.RectTransform r) {} public static void Center(UnityEngine.RectTransform r, UnityEngine.Vector2 s, UnityEngine.Vector2 o) {} public static void Top(UnityEngine.RectTransform r, UnityEngine.Vector2 s, float y) {} public static void Bottom(UnityEngine.RectTransform r, UnityEngine.Vector2 s, float y) {}
    public static UnityEngine.UI.Image Img(string n, UnityEngine.Transform p, UnityEngine.Color c, UnityEngine.Sprite s = null, bool sl = false) { return null; }
    public static TMPro.TextMeshProUGUI Label(string n, UnityEngine.Transform p, string t, float size, UnityEngine.Color c, TMPro.TextAlignmentOptions a, TMPro.FontStyles st = TMPro.FontStyles.Normal) { return null; }
    public static UnityEngine.UI.Button MakeButton(string n, UnityEngine.Transform p, UnityEngine.Color nc, UnityEngine.Color hc, out UnityEngine.UI.Image bg) { bg = null; return null; }
}
public static class DifficultyRules { public static float TrapDamageScale, ScoreScale; public static bool DangerMode, CoresRequired, HatchStartsUnlocked; public const float DangerDelaySeconds = 180f; public static FoeController.Difficulty Active; public static void SetDanger(bool b) {} public static void UseForLevelSelect() {} }
public class FoeController { public enum Difficulty { Easy, Normal, Hard } }
public class FoeSpawner : UnityEngine.MonoBehaviour { public void ClearFoes() {} }
public class SplitScreenCamera : UnityEngine.MonoBehaviour { public static SplitScreenCamera Current; public void SnapToPlayers() {} }
public class LightsOutScreen { public static bool IsActive, BlocksInput; }
public class LevelResults { public static bool BlocksInput; public static bool Complete(Action proceed) { return false; } }
public static class GameReset { public static void RestorePlayerHealth() {} public static void ResetRun() {} }
public static class CoopScore { public static void Add(int a, int p) {} public static int Earned(int p) { return 0; } }
public static class CoopRules { public static bool SinglePlayerMode; public static int SinglePlayerTarget; }
namespace UnityEngine
{
    public class Material : Object {}
    public class ScriptableObject : Object {}
    public static class Resources { public static T Load<T>(string n) where T : Object { return null; } public static T[] FindObjectsOfTypeAll<T>() where T : Object { return null; } }
    [AttributeUsage(AttributeTargets.All)] public class CreateAssetMenuAttribute : Attribute { public string fileName, menuName; }
}
namespace UnityEngine
{
    public class SpriteMask : Behaviour { public Sprite sprite; }
    public class CompositeCollider2DExtra {}
}
namespace UnityEngine.Tilemaps
{
    public class TilemapRenderer : UnityEngine.Renderer {}
    public class TilemapCollider2D : UnityEngine.Collider2D {}
}

public class StageLauncher : UnityEngine.MonoBehaviour {}
public class FloorController : UnityEngine.MonoBehaviour {}
