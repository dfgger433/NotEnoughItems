using System;
using System.Collections.Generic;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private enum CandidateSource { Inspector, Bookmark, Chain }

    private sealed class SupportedItems(Rect source, NativeTooltip.Content tip, string requirement,
        IReadOnlyList<CatalogItem> candidates, Action<CatalogItem>? selectCandidate, CandidateSource origin,
        RecipeIngredient? ingredient, (bool Expanded, bool Id, bool Category) settings,
        Func<(bool Expanded, bool Id, bool Category), NativeTooltip.Content> readTip)
    {
        internal readonly Rect Source = source;
        internal readonly string Requirement = requirement;
        internal readonly IReadOnlyList<CatalogItem> Candidates = candidates;
        internal readonly Action<CatalogItem>? SelectCandidate = selectCandidate;
        internal readonly CandidateSource Origin = origin;
        internal readonly RecipeIngredient? Ingredient = ingredient;
        internal (Recipe Recipe, int Index)? RecipeSlot;
        private NativeTooltip.Content _tip = tip;
        private (bool Expanded, bool Id, bool Category) _settings = settings;
        internal NativeTooltip.Content Tooltip((bool Expanded, bool Id, bool Category) current)
        {
            if (current != _settings)
            {
                _tip = readTip(current);
                _settings = current;
            }
            return _tip;
        }
    }

    private SupportedItems? _supportedItemsHover;
    private SupportedItems? _pinnedItems;
    private Rect _supportedItemsBox, _supportedItemsGrid, _supportedItemsDescription;
    private int _supportedItemsPage, _supportedItemsColumns, _supportedItemsStart, _supportedItemsEnd, _supportedItemsPages;
    private float _supportedItemsCell, _supportedItemsScroll, _supportedItemsMaxScroll;

    internal static bool SelectionShiftHeld => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

    private static bool ItemDetailsHeld => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
        KeyBinds.GetBind("expanddesc") != KeyCode.None && Input.GetKey(KeyBinds.GetBind("expanddesc"));

    private string? ConditionDetails(string? details, RecipeIngredient? input, bool includeDecoration = true)
    {
        if (input == null) return details;
        if (includeDecoration) details = SlotDecoration.Append(details, SlotDecoration.For(input).Details);
        if (input.IsLiquid) return details;
        void Append(string line) => details = string.IsNullOrEmpty(details) ? line : details + "\n" + line;
        if (input.MinimumCondition > 0)
            Append(L("recipe.minimum_condition", SlotConditionLayout.Percent(input.MinimumCondition)));
        if (input.NoMaxCondition) Append(L("recipe.not_full_condition"));
        if (input.RepairBelow is { } limit && (!input.NoMaxCondition || limit < RecipeIngredient.NativeNoMax))
            Append(L("recipe.condition", SlotConditionLayout.Format(0, limit)!));
        return details;
    }

    private BookmarkItemData? _previewData;
    private ItemPreview? _itemPreview;

    private ItemPreview PreviewFor(BookmarkItemData data)
    {
        if (!ReferenceEquals(_previewData, data))
        {
            _itemPreview = data.ReadPreview();
            _previewData = data;
        }
        return _itemPreview!;
    }

    // Native previews are inactive: they cannot load real children or run providers.
    // Keep the snapshot visible even when a prefab cannot produce a native description.
    private string SnapshotDetails(BookmarkItemData data)
    {
        var preview = PreviewFor(data);
        var text = L("bookmark.data.summary", data.ConditionPercent, data.Swatch, preview.Slots.Count);
        if (!string.IsNullOrWhiteSpace(preview.Label)) text += "\n" + L("bookmark.data.label", preview.Label);
        if (!string.IsNullOrWhiteSpace(preview.Suffix)) text += "\n" + preview.Suffix;
        if (preview.Rounds != null) text += "\n" + L("bookmark.data.rounds", preview.Rounds);
        const int limit = 5;
        for (int i = 0; i < Math.Min(limit, preview.Slots.Count); i++)
        {
            var slot = preview.Slots[i];
            text += "\n" + Display(slot.Id) + "  " + (slot.Quantity?.FullText ?? slot.Data!.ConditionPercent + "%");
        }
        if (preview.Slots.Count > limit) text += "\n" + L("bookmark.data.more", preview.Slots.Count - limit);
        return text;
    }

    // A displayed example is still a shortcut target, not the subject of the tooltip.
    private static NativeTooltip.Content? RequirementTooltip(RecipeIngredient? ingredient, CatalogItem? item,
        bool previewOnly, string? details, bool chinese, string? candidateHint)
    {
        if (PropertyQuery(ingredient) is not { } property) return null;
        if (!previewOnly && item is { IsVirtual: false }) return null;
        if (candidateHint != null) details += "\n" + NeiText.Get(candidateHint, chinese);
        return NativeTooltip.ForItem(PropertyTitle(property, chinese, showRequirement: true), null, details);
    }

    private string? _planHoverTitle, _drawnPlanTitle;

    // Called inside a clipped list/tree. Keep the window-space hit and the provider's
    // title; the overlay supplies the ungrouped mouse position after all panels paint.
    private void PlanHover(Rect hit, string title, string details, CatalogItem? item, RecipeIngredient? ingredient,
        string? conditionSummary)
    {
        // The plan already applied decorations and conditions before calling providers.
        // Do not regenerate those lines after a provider replaced or cleared the body.
        if (!string.IsNullOrEmpty(conditionSummary))
            details = SlotDecoration.Append(details, L("recipe.condition", conditionSummary))!;
        if (PropertyQuery(ingredient) != null)
        {
            if (item is { IsVirtual: true }) item = null;
            details = SlotDecoration.Append(details, L("recipe.candidates.property_hint", _plugin.RecipeKey))!;
        }
        _itemTip = NativeTooltip.ForItem(title, item, details, ItemDetailsHeld || PlayerCamera.alwaysExpandDescriptions,
            _plugin.Chinese, showId: _showTooltipId.Value, showCategory: _showTooltipCategory.Value);
        _itemTipSource = hit;
        _planHoverTitle = title;
    }

    private bool DrawPlanHover(Vector2 pointer, Vector2 guiSize)
    {
        if (_planHoverTitle == null && _drawnPlanTitle == null) return false;
        bool interactive = CanCopyTooltip;
        var content = _itemTip;
        var source = _itemTipSource;
        string? title = _planHoverTitle;
        if (interactive && _drawnItemTip is { } pinned)
        {
            if (_drawnPlanTitle == null) return false; // Keep an ordinary pinned item in front.
            pointer = pinned.Anchor;
            if (title == null || content == null || !source.Equals(pinned.Source))
                (source, title, content) = (pinned.Source, _drawnPlanTitle, pinned.Content);
        }
        if (title == null || content is not { } tip) return false;

        var (box, id, category, mod, scroll) = NeiSkin.PlanTooltip(pointer, source, guiSize, title, tip,
            interactive, interactive ? _itemTipScroll : 0f);
        if (box.width <= 0f) return false;
        _drawnPlanTitle = title;
        _itemTipScroll = interactive ? Math.Min(_itemTipScroll, scroll) : 0f;
        _drawnItemTip = (tip, pointer, source, box, id, category, mod, scroll);
        return true;
    }

    private void ItemHover(Rect source, string title, CatalogItem? item, string? details,
        IReadOnlyList<CatalogItem>? candidates = null, string? requirement = null, Action<CatalogItem>? selectCandidate = null,
        CandidateSource origin = CandidateSource.Inspector, RecipeIngredient? ingredient = null, float? liquidVolume = null,
        string? conditionSummary = null, BookmarkItemData? itemData = null, bool previewOnly = false, bool includeDecoration = true,
        (Recipe Recipe, int Index)? recipeSlot = null)
    {
        // Recipe providers have already seen (and may have cleared) the complete condition text.
        if (recipeSlot == null)
            details = conditionSummary == null ? ConditionDetails(details, ingredient, includeDecoration) : details + "\n" + L("recipe.condition", conditionSummary);
        if (PropertyQuery(ingredient) != null)
        {
            string key = _plugin.RecipeKey;
            var hint = L("recipe.candidates.property_hint", key);
            details = string.IsNullOrEmpty(details) ? hint : details + "\n" + hint;
        }
        bool offerCandidates = candidates is { Count: > 0 } && _pinnedItems == null && !DialogOpen && !_layoutEditing &&
            !_plugin.NativePointerActive && (_pinnedChainTip == null || origin == CandidateSource.Chain);
        bool pin = offerCandidates && TooltipCanInteract(SelectionShiftHeld, available: true, nested: origin == CandidateSource.Chain);
        string? candidateHint = !offerCandidates || pin ? null :
            origin == CandidateSource.Chain ? "recipe.candidates.chain_hint" : "recipe.candidates.show_hint";
        var propertyTip = RequirementTooltip(ingredient, item, previewOnly, details, _plugin.Chinese, candidateHint);
        if (recipeSlot != null && propertyTip is { } requirementTip)
            propertyTip = NativeTooltip.ForItem(title, null, requirementTip.Note);
        if (propertyTip == null && itemData != null)
            details = SnapshotDetails(itemData) + (string.IsNullOrEmpty(details) ? string.Empty : "\n" + details);
        var settings = (ItemDetailsHeld || PlayerCamera.alwaysExpandDescriptions, _showTooltipId.Value, _showTooltipCategory.Value);
        var tooltip = ReadTip(settings);
        if (string.IsNullOrWhiteSpace(tooltip.Name)) return;
        _planHoverTitle = null;
        _itemTip = tooltip;
        _itemTipSource = source;
        if (offerCandidates && (propertyTip == null || pin))
        {
            var hover = new SupportedItems(source, tooltip, NativeTooltip.PlainGameText(requirement ?? tooltip.Name),
                candidates!, selectCandidate, origin, ingredient, settings, ReadTip) { RecipeSlot = recipeSlot };
            _supportedItemsHover = hover;
            if (pin)
            {
                ClearItemTooltipInput();
                _pinnedItems = hover;
                _supportedItemsPage = 0;
            }
        }

        NativeTooltip.Content ReadTip((bool Expanded, bool Id, bool Category) options) =>
            propertyTip ?? NativeTooltip.ForSlot(title, item, details, options.Expanded, _plugin.Chinese, liquidVolume, options.Id, options.Category, itemData);
    }

    private void ClearSupportedItemsTip()
    {
        _supportedItemsHover = null;
        _pinnedItems = null;
        _supportedItemsBox = _supportedItemsGrid = _supportedItemsDescription = default;
        _supportedCopyId = null;
        _supportedItemsPage = _supportedItemsPages = 0;
        _supportedItemsScroll = _supportedItemsMaxScroll = 0f;
    }

    private bool CanUseSupportedItems(SupportedItems items) => !DialogOpen && !_layoutEditing && !_plugin.NativePointerActive && SelectionShiftHeld &&
        (items.Origin switch { CandidateSource.Bookmark => ShowLeft, CandidateSource.Chain => false, _ => _open || _treeOpen });

    private bool SupportedItemsHit(Vector2 pointer) =>
        _pinnedItems is { } items && CanUseSupportedItems(items) && _supportedItemsBox.Contains(pointer);

    // Handle the overlay before any sidebar controls or scrollers process this event.
    private void HandleSupportedItemsInput(Event e)
    {
        if (_pinnedItems is not { } items) return;
        if (!CanUseSupportedItems(items))
        {
            ClearSupportedItemsTip();
            return;
        }
        Vector2 pointer = e.mousePosition;
        bool inside = _supportedItemsBox.Contains(pointer);
        if (e.type == EventType.ScrollWheel)
        {
            // A visible popup wins where it overlaps the source. On an exposed
            // bookmark slot, Shift+wheel still cycles the bookmark variant.
            if (!inside && items.Origin == CandidateSource.Bookmark && items.Source.Contains(pointer))
            {
                ClearSupportedItemsTip();
                return;
            }
            Rect wheelSource = items.Origin == CandidateSource.Inspector ? items.Source : default;
            var target = TooltipPlacement.CandidateWheelAt(pointer, _supportedItemsBox, wheelSource, _supportedItemsDescription,
                _supportedItemsMaxScroll > 0f, _supportedItemsPages > 1);
            if (target == CandidateWheelTarget.None) return;
            float delta = TooltipPlacement.VerticalWheelDelta(e.delta, shiftHeld: true);
            if (target == CandidateWheelTarget.Description)
                _supportedItemsScroll = TooltipPlacement.ScrollText(_supportedItemsScroll, _supportedItemsMaxScroll, delta);
            else if (target == CandidateWheelTarget.Grid && delta != 0)
            {
                _supportedItemsPage = Wrap(_supportedItemsPage + Math.Sign(delta), _supportedItemsPages);
                // Don't use the old page's hit map if another input arrives before repaint.
                _supportedItemsGrid = default;
            }
            e.Use();
            return;
        }
        if (!inside)
        {
            if (e.type == EventType.MouseDown)
            {
                bool sourceClick = items.Origin == CandidateSource.Bookmark &&
                    TooltipPlacement.CandidateSourceClickDismisses(pointer, _supportedItemsBox, items.Source);
                ClearSupportedItemsTip();
                if (sourceClick) e.Use();
            }
            return;
        }
        if (e.type is not (EventType.MouseDown or EventType.MouseUp or EventType.MouseDrag)) return;
        if (e.type == EventType.MouseDown && (e.button == 0 || e.button == 1))
        {
            int index = TooltipPlacement.CandidateAt(_supportedItemsGrid, _supportedItemsColumns, _supportedItemsCell,
                _supportedItemsStart, _supportedItemsEnd, e.mousePosition);
            if (index >= 0)
            {
                CatalogItem candidate = items.Candidates[index];
                var select = items.SelectCandidate;
                ClearSupportedItemsTip();
                if (e.button == 0 && select != null) select(candidate);
                else Lookup(candidate.BrowseId, e.button == 1);
            }
        }
        e.Use();
    }

    private bool DrawSupportedItemsTip(Vector2 pointer)
    {
        var items = _pinnedItems ?? _supportedItemsHover;
        if (items == null) return false;

        const float margin = 4f, pad = 7f, line = 19f;
        float cell = 32f * IconScale;
        bool pinned = _pinnedItems != null;
        var viewport = new Rect(margin, margin, _width - 2 * margin, _height - 2 * margin);
        if (viewport.width < 2 * pad + cell + 4 || viewport.height < 2 * pad + 4 * line + cell + 8)
        {
            if (pinned) ClearSupportedItemsTip();
            return false;
        }
        int columns = Math.Min(10, (int)((viewport.width - 2 * pad - 4) / cell));
        float width = columns * cell + 2 * pad + 4;
        float textWidth = width - 2 * pad;
        bool expanded = ItemDetailsHeld || PlayerCamera.alwaysExpandDescriptions;
        var tip = items.Tooltip((expanded, _showTooltipId.Value, _showTooltipCategory.Value));
        var name = NeiSkin.FormatItemText(tip.Name);
        var detail = NeiSkin.FormatItemBody(tip);
        var title = NeiSkin.LayoutItemText(name.Rich, name.Shadow, textWidth);
        var body = NeiSkin.LayoutItemText(detail.Rich, detail.Shadow, textWidth, description: true);
        float nameHeight = Mathf.Min(2 * line, title.Height);
        const float footerGap = 4f;
        float available = viewport.height - 2 * pad - 2 * line - 8 - cell;
        var (idHeight, categoryHeight, modHeight) = NeiSkin.ItemFooterHeights(tip, textWidth);
        categoryHeight = Mathf.Min(categoryHeight, Mathf.Max(0f, available - nameHeight - idHeight - modHeight - footerGap));
        float footerHeight = idHeight + modHeight + categoryHeight;
        if (footerHeight > 0f) footerHeight += footerGap;
        if (nameHeight + footerHeight > available)
        {
            // Use the ordinary tooltip on very small viewports; do not leave an invisible hit map.
            if (pinned) ClearSupportedItemsTip();
            return false;
        }
        float bodyHeight = body.Height;
        float descriptionHeight = Mathf.Min(available - nameHeight - footerHeight, bodyHeight + (bodyHeight > 0f ? 3f : 0f));
        float header = pad + nameHeight + descriptionHeight + line + 4;
        float tail = line + footerHeight + pad + 4;
        int rows = (items.Candidates.Count + columns - 1) / columns;
        var page = TooltipPlacement.ItemListPage(rows, _supportedItemsPage, viewport.height - header - tail, cell);
        int first = page.Start * columns, end = Math.Min(items.Candidates.Count, page.End * columns);
        // Keep the popup and its wheel target stationary on a shorter last page.
        int visibleRows = pinned ? TooltipPlacement.ItemListPage(rows, 0, viewport.height - header - tail, cell).End : page.End - page.Start;
        var size = new Vector2(width, header + visibleRows * cell + tail);
        Rect box = pinned ? TooltipPlacement.AtSlot(items.Source, size, viewport) : TooltipPlacement.AtPointer(pointer, size, viewport);
        bool chainPreview = items.Origin == CandidateSource.Chain;
        if (chainPreview) _queuedItemTip = null; // Replaces the chain slot's plain fallback.
        var tray = new Rect(box.x + pad, box.y + header, box.width - 2 * pad, visibleRows * cell + 4);
        var grid = new Rect(tray.x + 2, tray.y + 2, columns * cell, (page.End - page.Start) * cell);
        var description = new Rect(box.x + pad, box.y + pad + nameHeight, textWidth, descriptionHeight);

        if (pinned)
        {
            _supportedItemsBox = box;
            _supportedItemsGrid = grid;
            _supportedItemsCell = cell;
            _supportedItemsColumns = columns;
            _supportedItemsPage = page.Index;
            _supportedItemsStart = first;
            _supportedItemsEnd = end;
            _supportedItemsPages = page.Pages;
        }
        int hovered = pinned ? TooltipPlacement.CandidateAt(grid, columns, cell, first, end, pointer) : -1;
        NeiSkin.TooltipBox(box);
        NeiSkin.ItemText(new Rect(box.x + pad, box.y + pad, textWidth, nameHeight), title.Rich, title.Shadow);
        float maxScroll = 0f;
        if (descriptionHeight > 0f)
            maxScroll = NeiSkin.ItemDescription(description, body.Rich, body.Shadow, bodyHeight, pinned ? _supportedItemsScroll : 0f, pinned);
        if (pinned)
        {
            _supportedItemsDescription = description;
            _supportedItemsMaxScroll = maxScroll;
            _supportedItemsScroll = Math.Min(_supportedItemsScroll, maxScroll);
        }
        NeiSkin.Label(new Rect(box.x + pad, tray.y - line - 2, textWidth, line),
            L("recipe.candidates.accepts_count", items.Requirement, items.Candidates.Count), muted: true);
        NeiSkin.BookmarkTint(tray, new Color32(195, 191, 202, 255));
        for (int i = first; i < end; i++)
        {
            var candidate = items.Candidates[i];
            var rect = TooltipPlacement.CandidateCell(grid, columns, cell, i - first);
            NeiSkin.Icon(rect, "recipe_slot");
            if (i == hovered) NeiSkin.Slot(rect, true, true);
            DrawItemSprite(new Rect(rect.x + 4, rect.y + 4, cell - 8, cell - 8), candidate.BrowseId, candidate, candidate.DisplayName);
            if (items.Ingredient is { IsLiquid: true } ingredient && DiagramAmount(ingredient, candidate) is { } volume)
                NeiSkin.SlotAmount(rect, volume);
            else NeiSkin.SlotLabels(rect, items.Ingredient);
        }
        string hint = chainPreview ? L("recipe.candidates.chain_hint") :
            !pinned ? L("recipe.candidates.pin_hint") :
            items.SelectCandidate != null ? L("recipe.candidates.select_hint") :
            L("recipe.candidates.recipe_hint");
        if (!chainPreview && page.Pages > 1) hint += $"  ·  ↕ {page.Index + 1}/{page.Pages}";
        NeiSkin.Label(new Rect(box.x + pad, tray.yMax + 1, textWidth, line), hint, muted: true);
        if (footerHeight > 0f)
        {
            bool copyEnabled = pinned && CanCopyTooltip;
            var (idRow, categoryRow, modRow) = NeiSkin.DrawItemFooter(new Rect(box.x + pad, box.yMax - pad - footerHeight + footerGap,
                textWidth, footerHeight - footerGap), tip, idHeight, categoryHeight,
                copyIdEnabled: copyEnabled && _showTooltipId.Value, copyCategoryEnabled: copyEnabled, copyModEnabled: copyEnabled);
            if (copyEnabled) _supportedCopyId = (idRow, tip.Id, categoryRow, tip.Category, modRow, tip.ModText);
        }
        if (hovered >= 0)
        {
            var candidate = items.Candidates[hovered];
            var amount = items.Ingredient is { } input ? DiagramAmount(input, candidate) : null;
            var (candidateTitle, candidateDetails) = items.RecipeSlot is { } slot
                ? RecipeSlotTooltip(slot.Recipe, slot.Index, false, candidate.BrowseId, candidate.DisplayName, null, amount?.Value, false)
                : (candidate.DisplayName, ConditionDetails(null, items.Ingredient));
            var candidateTip = NativeTooltip.ForItem(candidateTitle, candidate, candidateDetails, ItemDetailsHeld, _plugin.Chinese, amount?.LiquidVolume,
                _showTooltipId.Value, _showTooltipCategory.Value);
            QueueItemTip(pointer, TooltipPlacement.CandidateCell(grid, columns, cell, hovered - first), candidateTip, box);
        }
        return true;
    }
}
