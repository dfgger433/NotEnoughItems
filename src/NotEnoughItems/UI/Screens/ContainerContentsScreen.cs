using System;
using System.Collections.Generic;
using CUCoreLib.Data;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    // null means a non-container. An empty list is an explicitly empty container.
    private IReadOnlyList<ContainerSlot>? _containerSlots;
    private string? _containerLabel;

    private IReadOnlyList<ContainerSlot>? ReadContainerContents(string id)
    {
        var saved = _lookupData == null ? null : PreviewFor(_lookupData);
        _containerLabel = saved?.Label;
        if (saved is { IsContainer: true }) return saved.Slots;
        if (!_catalog.TryGetItem(id, out var entry) || entry.IsVirtual || entry.IsLiquid || entry.NativeItemInfo == null)
            return null;

        // CUCoreLib derives all custom items from LiquidItemInfo, including tools and bags.
        if (entry.NativeItemInfo is LiquidItemInfo { capacity: > 0f } vessel && float.IsFinite(vessel.capacity))
        {
            if (saved != null) return saved.Slots;
            var slots = new List<ContainerSlot>();
            if (vessel.defaultContents != null)
                foreach (var part in vessel.defaultContents)
                    if (part != null) ContainerSlot.AddLiquid(slots, part.liquidId, part.amount);
            return slots;
        }

        if (entry.NativeItemInfo is CustomItemInfo custom)
            return custom.Container == null ? null : saved?.Slots ?? Array.Empty<ContainerSlot>();

        return ReadPhysicalContainer(entry.Id, saved);
    }

    private static IReadOnlyList<ContainerSlot>? ReadPhysicalContainer(string id, ItemPreview? saved)
    {
        // Older snapshots don't mark an empty physical container. Check the definition
        // without instantiating it; never substitute another inventory item of this ID.
        if (!PlayerCamera.main) return null;
        try
        {
            var prefab = NativeTooltipPreview.ResolveItemPrefab(id);
            if (!prefab || !prefab!.TryGetComponent<Container>(out var container)) return null;
            if (saved != null) return saved.Slots;
            var slots = new List<ContainerSlot>();
            foreach (Transform child in container.transform)
                if (child.TryGetComponent<Item>(out var item) && !string.IsNullOrWhiteSpace(item.id))
                    slots.Add(new ContainerSlot("item:" + item.id, null));
            return slots;
        }
        catch (Exception error)
        {
            Debug.LogWarning("NEI could not inspect container definition: " + error.Message);
            return null;
        }
    }

    private void DrawContainerContents(RecipePanelLayout panel, RecipeMethod[] methods, int selected)
    {
        if (_containerSlots is not { } slots || _item is not { } id) return;
        var header = panel.Pages;
        var source = new Rect(header.x, header.y, header.height, header.height);
        ItemSlot(source, id, diagram: true, itemData: _lookupData);
        if (_containerSlots != slots) return;
        var caption = Rect.MinMaxRect(source.xMax + 4f, header.y, header.xMax, header.yMax);
        NeiSkin.CenteredPanelCaption(caption, string.IsNullOrWhiteSpace(_containerLabel) ? Display(id) : _containerLabel!);

        float cell = Mathf.Min(29f * IconScale, panel.Content.width - RecipePanelLayout.ScrollbarAllowance, panel.Content.height);
        if (cell < 9f) return;
        var grid = new ContainerGrid(panel.Content, cell, slots.Count);
        var bar = grid.Scrollbar;
        var e = Event.current;
        if (e.type == EventType.ScrollWheel && e.delta.y != 0 && GUI.enabled && GUIUtility.hotControl == 0 && !_dragRecipeScroll)
        {
            if (panel.CanScrollPage(e.mousePosition, grid.Height))
            {
                _recipeScroll.y = bar.Wheel(_recipeScroll.y, e.delta.y, cell);
                e.Use();
            }
            else if (!bar.Enabled && SwitchMethodOnWheel(panel, methods, selected, e)) return;
        }
        if (bar.Enabled)
            _recipeScroll.y = DrawTerminalScrollbar(bar, _recipeScroll.y, ref _dragRecipeScroll, ref _recipeScrollGrabOffset);
        else
        {
            _recipeScroll.y = 0;
            _dragRecipeScroll = false;
        }

        var (first, end) = grid.VisibleCells(_recipeScroll.y);
        GUI.BeginGroup(grid.Clip);
        try
        {
            for (int i = first; i < end; i++)
            {
                var rect = grid.Cell(i, _recipeScroll.y);
                if (i >= slots.Count)
                {
                    if (e.type == EventType.Repaint) NeiSkin.RecipeSlot(rect);
                    continue;
                }
                var slot = slots[i];
                string? details = slot.Count > 1 && e.type == EventType.Repaint && rect.Contains(e.mousePosition)
                    ? L("chain.tip.quantity", slot.Count) : null;
                ItemSlot(rect, slot.Id, diagram: true, amount: slot.Quantity, itemData: slot.Data, details: details,
                    clipping: grid.Clip, globalOffset: grid.Clip.position);
                if (_containerSlots != slots) break;
            }
        }
        finally { GUI.EndGroup(); }
    }
}
