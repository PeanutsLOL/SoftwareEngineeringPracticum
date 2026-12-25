using UnityEngine;

/// <summary>
/// One deployable canyon tile. Holds the occupying hero and paints the
/// hover / invalid / pending-placement highlights.
/// </summary>
public class MapCube : MonoBehaviour
{
    [HideInInspector]
    public HeroUnit heroUnit;

    [Tooltip("草地可放全部英雄；石头路只放近战；塔楼/城墙只放远程和奶妈。")]
    public MapCubeSlot slot = MapCubeSlot.Grass;

    private Renderer[] highlightRenderers;
    private MaterialPropertyBlock highlightBlock;
    private Color highlightBaseColor = Color.white;
    private bool highlightCached;

    public MapCubeHighlightState HoverState { get; private set; } = MapCubeHighlightState.None;
    public bool IsPendingPlacement { get; private set; }
    public bool IsHighlighted { get { return HoverState != MapCubeHighlightState.None || IsPendingPlacement; } }

    /// <summary>鼠标掠过地块时的描色。临时覆盖渲染器颜色，不改共享材质资源。</summary>
    public void SetHoverHighlight(MapCubeHighlightState state)
    {
        if (HoverState == state)
            return;
        HoverState = state;
        ApplyHighlight();
    }

    /// <summary>部署确认阶段，把候选地块标成金色，直到确认、取消或离开战斗。</summary>
    public void SetPendingPlacement(bool pending)
    {
        if (IsPendingPlacement == pending)
            return;
        IsPendingPlacement = pending;
        ApplyHighlight();
    }

    private void CacheHighlightRenderers()
    {
        if (highlightCached)
            return;
        highlightCached = true;
        highlightRenderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < highlightRenderers.Length; i++)
        {
            Renderer r = highlightRenderers[i];
            if (r == null)
                continue;
            Material material = r.sharedMaterial;
            if (material != null && material.HasProperty("_Color"))
            {
                highlightBaseColor = material.GetColor("_Color");
                break;
            }
        }
        highlightBlock = new MaterialPropertyBlock();
    }

    private void ApplyHighlight()
    {
        CacheHighlightRenderers();
        Color target = highlightBaseColor;
        bool colored = false;
        if (IsPendingPlacement)
        {
            target = Color.Lerp(highlightBaseColor, new Color(0.93f, 0.76f, 0.38f, 1f), 0.72f);
            colored = true;
        }
        else if (HoverState == MapCubeHighlightState.Browse)
        {
            target = Color.Lerp(highlightBaseColor, Color.white, 0.20f);
            colored = true;
        }
        else if (HoverState == MapCubeHighlightState.Valid)
        {
            target = Color.Lerp(highlightBaseColor, new Color(0.76f, 0.93f, 0.62f, 1f), 0.68f);
            colored = true;
        }
        else if (HoverState == MapCubeHighlightState.Invalid)
        {
            target = Color.Lerp(highlightBaseColor, new Color(0.76f, 0.33f, 0.27f, 1f), 0.68f);
            colored = true;
        }

        if (highlightRenderers == null)
            return;
        for (int i = 0; i < highlightRenderers.Length; i++)
        {
            Renderer renderer = highlightRenderers[i];
            if (renderer == null)
                continue;
            if (colored)
            {
                highlightBlock.Clear();
                highlightBlock.SetColor("_Color", target);
                renderer.SetPropertyBlock(highlightBlock);
            }
            else
            {
                renderer.SetPropertyBlock(null);
            }
        }
    }
}

/// <summary>地块类型：决定可部署的角色类型。</summary>
public enum MapCubeSlot
{
    Grass,      // 草地：全部英雄
    StoneRoad,  // 石头路：只能放近战
    TowerWall   // 塔楼 / 城墙 / 城门楼：只能放远程和奶妈
}

public enum MapCubeHighlightState
{
    None,
    Browse,
    Valid,
    Invalid
}
