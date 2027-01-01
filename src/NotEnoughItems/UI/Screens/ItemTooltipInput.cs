using System;
using BepInEx.Configuration;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private (NativeTooltip.Content Content, Vector2 Anchor, Rect Source, Rect Box, Rect IdRow, Rect CategoryRow, Rect ModRow, float MaxScroll)? _drawnItemTip;
    private float _itemTipScroll;
    private (Rect IdRow, string? Id, Rect CategoryRow, string? Category, Rect ModRow, string? Mod)? _supportedCopyId;
    private bool _tooltipCopyPressed;
    private (bool Id, bool Category) _lastTooltipVisibility;
    private (Vector2 Pointer, Rect Source, NativeTooltip.Content Content, Rect? ParentPopup)? _queuedItemTip;

    internal static ConfigEntry<bool> BindTooltipId(ConfigFile config) => config.Bind("NotEnoughItems", "ShowTooltipId", true,
        "Show item, liquid and entry IDs in NEI tooltips. Hold Shift and left-click an ID or mod name to copy it.");

    // Reuse the existing setting so players retain their opt-in preference.
    internal static ConfigEntry<bool> BindTooltipCategory(ConfigFile config) => config.Bind("NotEnoughItems", "ShowItemLabels", false,
        "Show item categories in NEI and native inventory tooltips.");

    internal bool ShowTooltipCategory => _showTooltipCategory.Value;

    private bool CanUseTooltip => !_layoutEditing && !_plugin.NativePointerActive;
    private bool CanCopyTooltip => TooltipCanInteract(SelectionShiftHeld, CanUseTooltip);

    // Never pin a child preview with the same Shift that holds its parent open.
    internal static bool TooltipCanInteract(bool shiftHeld, bool available, bool nested = false) => shiftHeld && available && !nested;

    private void ClearItemTooltipInput()
    {
        ResetDrawnItemTip();
        _supportedCopyId = null;
        _tooltipCopyPressed = false;
    }

    private void ResetDrawnItemTip()
    {
        _drawnItemTip = null;
        _itemTipScroll = 0f;
    }

    private bool ItemTooltipHit(Vector2 pointer) => _drawnItemTip is { } tip && tip.Box.Contains(pointer) && CanCopyTooltip;

    // Handle wheel and clicks before slots and scroll views underneath receive them.
    private void HandleItemTooltipInput(Event e)
    {
        if (!CanUseTooltip)
        {
            ClearItemTooltipInput();
            return;
        }
        bool interactive = CanCopyTooltip;
        var visibility = (_showTooltipId.Value, _showTooltipCategory.Value);
        if (_lastTooltipVisibility != visibility)
        {
            _lastTooltipVisibility = visibility;
            ResetDrawnItemTip();
            _supportedCopyId = null;
        }
        Vector2 pointer = e.mousePosition;
        if (_drawnItemTip is { } tip && !TooltipPlacement.KeepItemTip(pointer, tip.Anchor, tip.Source, tip.Box, interactive))
            ResetDrawnItemTip();

        if (!interactive)
        {
            _tooltipCopyPressed = false;
            return;
        }
        if (e.type == EventType.MouseUp && e.button == 0 && _tooltipCopyPressed)
        {
            _tooltipCopyPressed = false;
            e.Use();
            return;
        }
        if (e.type == EventType.MouseDown && e.button == 0) _tooltipCopyPressed = false;

        bool overItemTip = ItemTooltipHit(pointer);
        if (e.type == EventType.ScrollWheel && _drawnItemTip is { } pinned)
        {
            Rect wheelSource = pinned.MaxScroll > 0f && !e.control && !AltHeld(e) ? pinned.Source : default;
            if (TooltipPlacement.PinnedWheelHit(pointer, pinned.Box, wheelSource))
            {
                float delta = TooltipPlacement.VerticalWheelDelta(e.delta, shiftHeld: true);
                _itemTipScroll = TooltipPlacement.ScrollText(_itemTipScroll, pinned.MaxScroll, delta);
                e.Use();
                return;
            }
        }

        (Rect IdRow, string? Id, Rect CategoryRow, string? Category, Rect ModRow, string? Mod) rows = default;
        if (overItemTip && _drawnItemTip is { } item)
            rows = (item.IdRow, item.Content.Id, item.CategoryRow, item.Content.Category, item.ModRow, item.Content.ModText);
        else if (SupportedItemsHit(pointer) && _supportedCopyId is { } supported)
            rows = supported;

        var idRow = _showTooltipId.Value ? rows.IdRow : default;
        if (CopyTooltipValueAt(rows.Id, idRow, rows.Category, rows.CategoryRow, rows.Mod, rows.ModRow,
            pointer, e.type, e.button, interactive) is { } copied)
        {
            GUIUtility.systemCopyBuffer = copied;
            _tooltipCopyPressed = true;
            Status(L("tooltip.copied", copied));
            e.Use();
        }
        else if (overItemTip && e.type is (EventType.MouseDown or EventType.MouseUp or EventType.MouseDrag))
            e.Use();
        else if (e.type is (EventType.MouseDown or EventType.ScrollWheel))
            ResetDrawnItemTip();
    }

    internal static string? CopyTooltipValueAt(string? id, Rect idRow, string? category, Rect categoryRow,
        string? mod, Rect modRow, Vector2 pointer, EventType type, int button, bool shift)
    {
        if (!shift || type != EventType.MouseDown || button != 0) return null;
        return idRow.Contains(pointer) ? id : categoryRow.Contains(pointer) ? category : modRow.Contains(pointer) ? mod : null;
    }

    private void QueueItemTip(Vector2 pointer, Rect source, NativeTooltip.Content content, Rect? parentPopup = null) =>
        _queuedItemTip = (pointer, source, content, parentPopup);

    private void DrawQueuedItemTip()
    {
        // Shift retains a top-level tip and its scroll offset across the gap to
        // the box. Child previews follow their slot and never publish an input box.
        bool interactive = TooltipCanInteract(SelectionShiftHeld, CanUseTooltip, nested: _queuedItemTip?.ParentPopup != null);
        var next = _queuedItemTip;
        if (interactive && _drawnItemTip is { } last)
        {
            // Keep the pinned position across the gap, not stale state when the source refreshes.
            var contentAtSource = next is { } current && current.Source.Equals(last.Source)
                ? last.Content.RefreshPinned(current.Content) : last.Content;
            next = (last.Anchor, last.Source, contentAtSource, null);
        }
        else
            ResetDrawnItemTip();
        if (next is not { } tip) return;
        var (anchor, source, content, parentPopup) = tip;
        var display = content.Customize(_plugin.Chinese);
        var (box, idRow, categoryRow, modRow, maxScroll) = NeiSkin.ItemTooltip(anchor, new Vector2(_width, _height), display,
            copyIdEnabled: interactive && _showTooltipId.Value, copyCategoryEnabled: interactive, copyModEnabled: interactive,
            scrollOffset: _itemTipScroll);
        if (parentPopup == null && box.width > 0f)
        {
            _itemTipScroll = Math.Min(_itemTipScroll, maxScroll);
            _drawnItemTip = (content, anchor, source, box, idRow, categoryRow, modRow, maxScroll);
            if (NeiDiagnostics.Enabled)
            {
                string key = content.Id + "\n" + content.Name + "\n" + content.Category;
                if (!string.Equals(_debugLastTooltip, key, StringComparison.Ordinal) &&
                    NeiDiagnostics.CaptureAction("ui.tooltip", $"id={NeiDiagnostics.Value(content.Id)} name={NeiDiagnostics.Value(content.Name)} category={NeiDiagnostics.Value(content.Category)} mod={NeiDiagnostics.Value(content.ModText)} description_length={content.Description.Length} copy_enabled={interactive}"))
                    _debugLastTooltip = key;
            }
        }
        else ResetDrawnItemTip();
    }
}
