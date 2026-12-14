using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TopDownJump = Cainos.PixelArtTopDown_Basic.TopDownJump;

/// <summary>
/// WHERE THE PLAYER IS DRAWN in the top-down world (made by the tools; nothing to add by hand).
///
/// The body and its colliders stay on the ground spot, but TopDownJump draws a raised copy of the sprite ("JumpVisual") while the player
/// jumps, falls or stands higher up, often on another sorting layer. Effects that belong to the player ask here instead of the body:
///   Height       how far above the ground spot the sprite is drawn right now.
///   GetSorting   the sorting layer and order the sprite is drawn with right now.
///   DrawOver     draws the player on top of something they are inside (a wall being climbed).
///   KeepOnTop    draws an effect above every level, so no tilemap can ever hide it.
/// A player without a TopDownJump just gets Height 0 and the sprite's own sorting.
/// </summary>
public sealed class PlayerView
{
    private readonly GameObject player;
    private readonly TopDownJump jump;
    private SortingGroup jumpGroup;
    private SpriteRenderer body;
    private readonly HashSet<string> reported = new HashSet<string>();

    private const int TopOrder = 10000;   // the order TopDownJump draws jumpers at: above anything a layer normally holds

    public PlayerView(GameObject player)
    {
        this.player = player;
        jump = player.GetComponentInParent<TopDownJump>();
    }

    public float Height { get { return jump != null ? jump.Height : 0f; } }

    public void GetSorting(out int layerId, out int order)
    {
        Find();

        if (jumpGroup != null && jumpGroup.gameObject.activeInHierarchy)
        {
            layerId = jumpGroup.sortingLayerID;
            order = jumpGroup.sortingOrder;
            return;
        }

        layerId = body != null ? body.sortingLayerID : 0;
        order = body != null ? body.sortingOrder : 0;
    }

    /// <summary>
    /// Puts everything under "root" in one Sorting Group above the world, on the layer a jumper is drawn on. The group decides where it
    /// all goes, whatever layer is set on the parts; their orders only arrange them among themselves. Call every frame it is shown.
    /// </summary>
    public void KeepOnTop(GameObject root)
    {
        SortingGroup group = root.GetComponent<SortingGroup>();
        if (group == null) group = root.AddComponent<SortingGroup>();

        int layerId;
        int order;
        GetTop(out layerId, out order);
        group.sortingLayerID = layerId;
        group.sortingOrder = order;
    }

    /// <summary>One Console line per effect and level, to show that it fired and where it is drawn.</summary>
    public void Report(string what)
    {
        int level = jump != null ? jump.Level : 0;
        if (!reported.Add(what + level)) return;

        int layerId, order, topLayerId, topOrder;
        GetSorting(out layerId, out order);
        GetTop(out topLayerId, out topOrder);
        SortingGroup outer = player.GetComponentInParent<SortingGroup>();

        Debug.Log("[PlayerView] " + what + " fired on level " + level + " (" + (jump != null ? "TopDownJump found" : "no TopDownJump") +
                  "). Player drawn on '" + SortingLayer.IDToName(layerId) + "' order " + order +
                  ", effect on '" + SortingLayer.IDToName(topLayerId) + "' order " + topOrder +
                  (outer != null ? ", player Sorting Group on '" + SortingLayer.IDToName(outer.sortingLayerID) + "' order " + outer.sortingOrder : "") + ".", player);
    }

    private void GetTop(out int layerId, out int order)
    {
        int playerLayer;
        int playerOrder;
        GetSorting(out playerLayer, out playerOrder);
        order = Mathf.Max(playerOrder, TopOrder) + 1;

        if (jump != null)
        {
            layerId = jump.TopSortingLayerId;
            return;
        }

        SortingLayer[] layers = SortingLayer.layers;
        layerId = layers.Length > 0 ? layers[layers.Length - 1].id : playerLayer;
    }

    public void DrawOver(int layerId, int order)
    {
        if (jump != null) jump.SetDrawOver(layerId, order);
    }

    public void ClearDrawOver()
    {
        if (jump != null) jump.ClearDrawOver();
    }

    /// <summary>True when something on layer A / order A is drawn over something on layer B / order B.</summary>
    public static bool IsAbove(int layerA, int orderA, int layerB, int orderB)
    {
        int a = SortingLayer.GetLayerValueFromID(layerA);
        int b = SortingLayer.GetLayerValueFromID(layerB);
        return a != b ? a > b : orderA > orderB;
    }

    private void Find()
    {
        if (jumpGroup == null && jump != null)
        {
            SortingGroup[] groups = jump.GetComponentsInChildren<SortingGroup>(true);
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i].name != "JumpVisual") continue;
                jumpGroup = groups[i];
                body = jumpGroup.transform.parent.GetComponent<SpriteRenderer>();   // the sprite the jump copies
                break;
            }
        }

        if (body == null) body = player.GetComponent<SpriteRenderer>();
        if (body == null) body = player.GetComponentInChildren<SpriteRenderer>();
    }
}
