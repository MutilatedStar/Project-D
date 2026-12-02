using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;
using Cainos.PixelArtTopDown_Basic;

/// <summary>
/// Put this on the SAME object as FakeDepthShadows. It runs after the shadow scripts every frame and fixes three things:
///
///   1. LEVEL: a shadow is never drawn on a Sorting Layer ABOVE the level its owner stands on. A player who is drawn above all
///      levels still throws a shadow on the ground level he stands on.
///   2. OVERLAPS: shadows that overlap darken the ground only once per level (needs ShadowOnce.shader in Assets/Resources).
///   3. EXTRA SHADOWS: the small blob shadows of the jump (JumpShadow) and the fall (FallShadow), and the shadow of a raised
///      copy (FallSprite), are hidden, so one thing never has two shadows.
///
/// It reads FakeDepthShadows' lists by name, so FakeDepthShadows itself needs no change.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]
public class ShadowFixes : MonoBehaviour
{
    [Tooltip("Overlapping shadows darken the ground only once (needs ShadowOnce.shader in Assets/Resources).")]
    [SerializeField] private bool mergeOverlaps = true;
    [Tooltip("Hides JumpShadow, FallShadow and a child called Shadow on players and falling things, since FakeDepthShadows already throws one.")]
    [SerializeField] private bool hideExtraShadows = true;

    private static readonly string[] ExtraNames = { "JumpShadow", "FallShadow", "Shadow" };

    private FieldInfo spriteList, tileList, colorField, sourceField, shadowField, cloneField;
    private Shader shader;
    private float nextFind;
    private readonly List<Component> fallers = new List<Component>();
    private DepthEdgeShadows[] edges = new DepthEdgeShadows[0];
    private readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
    private readonly Dictionary<int, Material> spriteMaterials = new Dictionary<int, Material>();
    private readonly Dictionary<int, Material[]> edgeMaterials = new Dictionary<int, Material[]>();
    private int[] planeOrder = new int[0];
    private bool[] planeKnown = new bool[0];

    private void Awake()
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        System.Type fake = typeof(FakeDepthShadows);
        spriteList = fake.GetField("spriteEntries", any);
        tileList = fake.GetField("tileEntries", any);
        colorField = fake.GetField("shadowColor", any);

        System.Type spriteEntry = fake.GetNestedType("SpriteEntry", BindingFlags.NonPublic);
        System.Type tileEntry = fake.GetNestedType("TileEntry", BindingFlags.NonPublic);
        if (spriteList == null || tileList == null || colorField == null || spriteEntry == null || tileEntry == null)
        {
            Debug.LogWarning("ShadowFixes: could not read FakeDepthShadows (it was changed?). ShadowFixes is switched off.", this);
            enabled = false;
            return;
        }
        sourceField = spriteEntry.GetField("source");
        shadowField = spriteEntry.GetField("shadow");
        cloneField = tileEntry.GetField("cloneRenderer");

        shader = Resources.Load<Shader>("ShadowOnce");
        if (shader == null)
        {
            Debug.LogWarning("ShadowFixes: ShadowOnce.shader was not found. Put it in a folder called Resources inside Assets, " +
                             "or overlapping shadows will still stack. Everything else still works.", this);
        }
    }

    private void OnDisable()
    {
        ShowHidden();
    }

    private void OnDestroy()
    {
        foreach (Material m in spriteMaterials.Values) Destroy(m);
        foreach (Material[] pair in edgeMaterials.Values)
        {
            for (int i = 0; i < pair.Length; i++) Destroy(pair[i]);
        }
    }

    private void LateUpdate()
    {
        FakeDepthShadows fake = FakeDepthShadows.Current;
        TopDownLevelWorld world = TopDownLevelWorld.Active;
        if (fake == null || world == null || !world.HasTilemaps)
        {
            ShowHidden();
            return;
        }

        if (Time.unscaledTime >= nextFind)
        {
            nextFind = Time.unscaledTime + 0.5f;
            FindThings();
        }

        ReadPlanes(world);
        if (hideExtraShadows) HideExtras();
        else ShowHidden();

        FixSpriteShadows(fake, world);

        if (mergeOverlaps && shader != null)
        {
            Shader.SetGlobalFloat("_ShadowOnceAlpha", ((Color)colorField.GetValue(fake)).a);
            FixTileShadows(fake, world);
            FixEdgeShadows(world);
        }
    }

    private void FindThings()
    {
        fallers.Clear();
        fallers.AddRange(FindObjectsByType<TopDownJump>(FindObjectsSortMode.None));
        fallers.AddRange(FindObjectsByType<TopDownFaller>(FindObjectsSortMode.None));
        edges = FindObjectsByType<DepthEdgeShadows>(FindObjectsSortMode.None);
    }

    // Where each level's shadows lie: just above the highest Tilemap of that level on its own Sorting Layer.
    private void ReadPlanes(TopDownLevelWorld world)
    {
        int count = world.LevelCount;
        if (planeOrder.Length != count)
        {
            planeOrder = new int[count];
            planeKnown = new bool[count];
        }

        for (int level = 0; level < count; level++)
        {
            int layerId = world.SortingLayerIdOf(level);
            int top = int.MinValue;
            Tilemap[] maps = world.TilemapsOf(level);
            for (int i = 0; i < maps.Length; i++)
            {
                TilemapRenderer r = maps[i] != null ? maps[i].GetComponent<TilemapRenderer>() : null;
                if (r != null && r.sortingLayerID == layerId) top = Mathf.Max(top, r.sortingOrder);
            }
            planeKnown[level] = top != int.MinValue;
            planeOrder[level] = planeKnown[level] ? top + 1 : 0;
        }
    }

    // ------------------------------------------------------------ extra shadows

    private void HideExtras()
    {
        for (int i = 0; i < fallers.Count; i++)
        {
            if (fallers[i] == null) continue;
            for (int n = 0; n < ExtraNames.Length; n++)
            {
                Transform child = fallers[i].transform.Find(ExtraNames[n]);
                SpriteRenderer r = child != null ? child.GetComponent<SpriteRenderer>() : null;
                if (r == null) continue;

                r.forceRenderingOff = true;
                hidden.Add(r);
            }
        }
    }

    private void ShowHidden()
    {
        foreach (Renderer r in hidden)
        {
            if (r != null) r.forceRenderingOff = false;
        }
        hidden.Clear();
    }

    // ------------------------------------------------------------ sprite shadows

    private void FixSpriteShadows(FakeDepthShadows fake, TopDownLevelWorld world)
    {
        foreach (object entry in (IList)spriteList.GetValue(fake))
        {
            SpriteRenderer source = sourceField.GetValue(entry) as SpriteRenderer;
            SpriteRenderer shadow = shadowField.GetValue(entry) as SpriteRenderer;
            if (source == null || shadow == null || !shadow.enabled) continue;

            // The raised copy of a falling thing, and the blob shadows themselves, never throw a second shadow.
            if (hideExtraShadows && (source.name == "FallSprite" || System.Array.IndexOf(ExtraNames, source.name) >= 0))
            {
                shadow.enabled = false;
                continue;
            }

            int layerId = shadow.sortingLayerID;
            int order = shadow.sortingOrder;

            // Never on a Sorting Layer above the level its owner stands on.
            ILevelFaller owner = source.GetComponentInParent<ILevelFaller>();
            Behaviour script = owner as Behaviour;
            if (script != null && script.isActiveAndEnabled)
            {
                int level = Mathf.Clamp(owner.Level, 0, planeOrder.Length - 1);
                int levelLayer = world.SortingLayerIdOf(level);
                if (SortingLayer.GetLayerValueFromID(levelLayer) < SortingLayer.GetLayerValueFromID(layerId))
                {
                    layerId = levelLayer;
                    if (planeKnown[level]) order = planeOrder[level];
                }
            }

            shadow.sortingLayerID = layerId;
            shadow.sortingOrder = order;

            // Overlapping shadows on one level draw once.
            if (mergeOverlaps && shader != null)
            {
                int plane = world.LevelOfSortingLayer(layerId);
                if (plane >= 0) shadow.sharedMaterial = SpriteMaterial(plane);
            }
        }
    }

    // ------------------------------------------------------------ tile shadows (FakeDepthShadows with Include Tilemaps ticked)

    private void FixTileShadows(FakeDepthShadows fake, TopDownLevelWorld world)
    {
        foreach (object entry in (IList)tileList.GetValue(fake))
        {
            TilemapRenderer r = cloneField.GetValue(entry) as TilemapRenderer;
            if (r == null) continue;

            int plane = world.LevelOfSortingLayer(r.sortingLayerID);
            if (plane < 0) continue;

            Material m = SpriteMaterial(plane);
            if (r.sharedMaterial != m) r.sharedMaterial = m;
        }
    }

    // ------------------------------------------------------------ edge shadows (DepthEdgeShadows)

    private void FixEdgeShadows(TopDownLevelWorld world)
    {
        for (int e = 0; e < edges.Length; e++)
        {
            if (edges[e] == null) continue;

            Transform root = edges[e].transform;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (!child.name.StartsWith("Depth Edge Shadow")) continue;

                MeshRenderer r = child.GetComponent<MeshRenderer>();
                if (r == null) continue;

                int plane = world.LevelOfSortingLayer(r.sortingLayerID);
                if (plane < 0) continue;

                Material[] pair = EdgeMaterials(plane);
                if (r.sharedMaterial != pair[0]) r.sharedMaterials = pair;
            }
        }
    }

    // ------------------------------------------------------------ materials

    // One per level, so a shadow on one level never blocks a shadow on another.
    private Material SpriteMaterial(int level)
    {
        Material m;
        if (!spriteMaterials.TryGetValue(level, out m) || m == null)
        {
            m = MakeMaterial(level, CompareFunction.NotEqual, StencilOp.Replace, true, false);
            spriteMaterials[level] = m;
        }
        return m;
    }

    // Two passes: full strength where no sprite shadow lies, and only the darkness still missing where one does.
    private Material[] EdgeMaterials(int level)
    {
        Material[] pair;
        if (!edgeMaterials.TryGetValue(level, out pair) || pair[0] == null)
        {
            pair = new[]
            {
                MakeMaterial(level, CompareFunction.NotEqual, StencilOp.Keep, false, false),
                MakeMaterial(level, CompareFunction.Equal, StencilOp.Keep, false, true)
            };
            edgeMaterials[level] = pair;
        }
        return pair;
    }

    private Material MakeMaterial(int level, CompareFunction compare, StencilOp pass, bool isSprite, bool topUp)
    {
        Material m = new Material(shader);
        m.hideFlags = HideFlags.HideAndDontSave;
        m.SetFloat("_Ref", level + 1);
        m.SetFloat("_Comp", (float)compare);
        m.SetFloat("_Pass", (float)pass);
        m.SetFloat("_IsSprite", isSprite ? 1f : 0f);
        m.SetFloat("_TopUp", topUp ? 1f : 0f);
        return m;
    }
}
