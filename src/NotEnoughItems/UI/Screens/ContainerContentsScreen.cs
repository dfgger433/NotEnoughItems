using System;
using System.Collections.Generic;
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

        if (entry.NativeItemInfo is LiquidItemInfo vessel)
        {
            if (saved != null) return saved.Slots;
            var slots = new List<ContainerSlot>();
            if (vessel.defaultContents != null)
                foreach (var part in vessel.defaultContents)
                    if (part != null) ContainerSlot.AddLiquid(slots, part.liquidId, part.amount);
            return slots;
        }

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
        var area = panel.Content;
        float cell = Mathf.Min(29f * IconScale, area.width, area.height);
        if (cell < 9f) return;
        if (area.height >= 2 * cell + 5f)
        {
            var source = new Rect(area.x, area.y, cell, cell);
            ItemSlot(source, id, diagram: true, itemData: _lookupData);
            if (_containerSlots != slots) return;
            var caption = Rect.MinMaxRect(source.xMax + 4f, area.y, area.xMax, source.yMax);
            NeiSkin.CenteredPanelCaption(caption, string.IsNullOrWhiteSpace(_containerLabel) ? Display(id) : _containerLabel!);
            area.yMin = source.yMax + 5f;
        }

        int columns = Math.Max(1, (int)(area.width / cell));
        int size = columns * Math.Max(1, (int)(area.height / cell));
        int pages = Math.Max(1, (slots.Count + size - 1) / size);
        int delta = DrawPageArrows(panel, pages > 1);
        var e = Event.current;
        if (e.type == EventType.ScrollWheel && e.delta.y != 0 && GUI.enabled && GUIUtility.hotControl == 0)
        {
            delta = panel.PageWheelDirection(e.mousePosition, e.delta.y, pages, area.height);
            if (delta != 0) e.Use();
            else if (pages == 1 && SwitchMethodOnWheel(panel, methods, selected, e)) return;
        }
        int page = Wrap(Math.Clamp(_recipeIndex / size, 0, pages - 1) + delta, pages);
        _recipeIndex = page * size;
        DrawPageTitle(panel, page + 1, pages);
        if (slots.Count == 0) NeiSkin.Label(area, L("recipe.container.empty"), TextAnchor.MiddleCenter, muted: true);
        int visible = Math.Min(size, slots.Count - _recipeIndex);
        for (int i = 0; i < visible; i++)
        {
            var slot = slots[_recipeIndex + i];
            var rect = TooltipPlacement.CenteredGridCell(area, cell, columns, visible, i);
            ItemSlot(rect, slot.Id, diagram: true, amount: slot.Quantity, itemData: slot.Data);
            if (_containerSlots != slots) break;
        }
    }
}
