using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private void ItemSlot(Rect rect, string id, bool bookmarked = false, Sprite? overrideIcon = null, SlotQuantity? amount = null,
        string? fallback = null, Rect? clipping = null, Vector2? globalOffset = null, string? details = null,
        int requirement = -1, bool belowRequirement = false, bool catalogSlot = false,
        bool interactive = true, Color? backing = null, string? corner = null, bool diagram = false,
        IReadOnlyList<CatalogItem>? candidates = null, string? candidateRequirement = null, bool iconOnly = false,
        RecipeIngredient? requirementIngredient = null, Action<CatalogItem>? selectCandidate = null,
        CandidateSource candidateSource = CandidateSource.Inspector, BookmarkSlotAlert alert = BookmarkSlotAlert.None, BookmarkCell? bookmark = null,
        BookmarkItemData? itemData = null, RecipeOutput? output = null, (Recipe Recipe, int Index)? recipeSlot = null)
    {
        _catalog.TryGetItem(id, out var item);
        var recipeBookmark = id.StartsWith("recipe/", StringComparison.Ordinal) ? _catalog.Recipes.FirstOrDefault(r => RecipeKey(r) == id) : null;
        var result = recipeBookmark?.Outputs.FirstOrDefault();
        output ??= result;
        var decoration = output == null ? SlotDecoration.Empty : SlotDecoration.For(output);
        if (!string.IsNullOrEmpty(decoration.Badge))
            corner = string.IsNullOrEmpty(corner) ? decoration.Badge : decoration.Badge + " " + corner;
        if (result != null) _catalog.TryGetItem(result.BrowseId, out item);
        bool missingBookmark = bookmark?.IsMissingItem == true;
        string title;
        if (!string.IsNullOrWhiteSpace(fallback)) title = fallback!;
        else if (recipeBookmark != null) title = recipeBookmark.Name;
        else if (requirementIngredient?.MatchesAny == true && IsRequirementBrowseId(id, requirementIngredient))
            title = RequirementTitle(requirementIngredient);
        else title = bookmark != null ? BookmarkItemTitle(bookmark, item) : item?.DisplayName ?? id;
        var e = Event.current;
        bool hover = rect.Contains(e.mousePosition);
        Vector2 position = globalOffset.GetValueOrDefault();
        var absolute = rect; absolute.position += position;
        if (clipping.HasValue)
        {
            var area = clipping.Value;
            absolute = Rect.MinMaxRect(Mathf.Max(area.xMin, absolute.xMin), Mathf.Max(area.yMin, absolute.yMin),
                Mathf.Min(area.xMax, absolute.xMax), Mathf.Min(area.yMax, absolute.yMax));
            hover &= absolute.width > 0 && absolute.height > 0 && area.Contains(e.mousePosition + position);
        }
        bool expanded = requirement >= 0 && _expandedRequirement == requirement;
        if (diagram) NeiSkin.RecipeSlot(rect);
        if (backing is { } tint) NeiSkin.BookmarkTint(rect, tint);
        if (alert != BookmarkSlotAlert.None) NeiSkin.SlotAlert(rect, alert);
        if (hover || bookmarked || expanded) NeiSkin.Slot(rect, hover, bookmarked || expanded);
        var artwork = new Rect(rect.x + 4, rect.y + 4, rect.width - 8, rect.height - 8);
        if (missingBookmark) DrawSprite(artwork, null, Color.white, "?");
        else DrawItemSprite(artwork, result?.BrowseId ?? id, item, iconOnly ? null : title,
            requirementIngredient, overrideIcon, result?.IsLiquid == true);
        if (belowRequirement)
            NeiSkin.SlotWarning(rect);
        NeiSkin.SlotLabels(rect, requirementIngredient, amount, alert, iconOnly ? null : corner,
            !iconOnly && requirement >= 0 ? (expanded ? "−" : "+") : null, belowRequirement);
        if (e.type == EventType.Repaint && absolute.width > 0 && absolute.height > 0)
        {
            if (!missingBookmark) RegisterItemTarget(absolute, id, PropertyQuery(requirementIngredient), itemData);
            if (hover)
            {
                // Recipe diagrams only preview alternatives; bookmarks can lock a particular one.
                bool previewOnly = bookmark?.ShowRequirement ?? (requirementIngredient?.MatchesAny == true);
                if (!previewOnly && amount is { Liquid: true } volume)
                    details = (string.IsNullOrEmpty(details) ? string.Empty : details + "\n") + L("item.volume", volume.FullText);
                if (catalogSlot && !DialogOpen)
                {
                    var shortcut = _orderMode ? L("order.catalog.hint", KeyLabel(_plugin.BookmarkKey, _plugin.Chinese)) : L("order.middle_hint");
                    details = (string.IsNullOrEmpty(details) ? string.Empty : details + "\n") + shortcut;
                    if (!_orderMode && _right.Contains(e.mousePosition) && FavoriteForProduct(id) != null)
                        details += "\n" + L("bookmark.help.order_favorite");
                }
                if (recipeSlot is { } slot)
                {
                    (title, details) = RecipeSlotTooltip(slot.Recipe, slot.Index, output != null, id,
                        title, details, amount?.Value, previewOnly);
                }
                else details = SlotDecoration.Append(details, decoration.Details);
                ItemHover(absolute, title, item, details, candidates, candidateRequirement, selectCandidate, candidateSource,
                    requirementIngredient, amount?.LiquidVolume, itemData: itemData, previewOnly: previewOnly, recipeSlot: recipeSlot);
            }
        }
        if (!hover || !interactive) return;
        // Middle orders are dispatched once in Plugin.ReadInput, including for paint-only slots.
        if (e.type != EventType.MouseDown || e.button is not (0 or 1) || (PlayerCamera.main && PlayerCamera.main.dragItem)) return;
        bool alt = AltHeld(e);
        if (alt) ToggleBookmark(id);
        else if (e.button == 0 && requirement >= 0) _expandedRequirement = expanded ? -1 : requirement;
        else if (catalogSlot && _orderMode && !DialogOpen && e.button is 0 or 1)
        {
            if (e.button == 0)
            {
                CloseRecipe();
                _treeOpen = false;
                ClearChainTip();
                ClearItemTooltipInput();
                OpenOrderAmount(id);
            }
            else Lookup(id, usage: true);
        }
        else if (!_orderMode && CanGiveSlot(catalogSlot, id, item, e.button, e.shift, alt)) GiveSlot(item!, e.button, catalogSlot ? "catalog" : "slot");
        else if (e.button == 0 || e.button == 1)
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.CaptureAction("item.action", $"phase=lookup source={(catalogSlot ? "catalog" : "slot")} id={NeiDiagnostics.Value(id)} button={e.button} shift={e.shift} alt={alt} mode={NeiActions.Mode}");
            Lookup(id, e.button == 1);
        }
        e.Use();
    }

    private (string Title, string Details) RecipeSlotTooltip(Recipe recipe, int index, bool output, string id,
        string title, string? details, double? amount, bool previewOnly)
    {
        if (output)
        {
            var product = recipe.Outputs[index];
            if (!product.IsLiquid && !product.BaseCondition.HasValue && product.Condition < 1f)
                details = SlotDecoration.Append(details, L("recipe.condition", SlotConditionLayout.Percent(product.Condition)));
            details = SlotDecoration.Append(details, SlotDecoration.For(product).Details);
            return PlanTooltip.Customize(title, details ?? string.Empty, null, 0, id, recipe.Id, "output",
                product.Amount, 0, 0, 0, 0, product.IsLiquid, index);
        }

        var input = recipe.Inputs[index].ForRepair(recipe);
        if (previewOnly && PropertyQuery(input) is { } property)
        {
            title = PropertyTitle(property, _plugin.Chinese, showRequirement: true);
            id = input.BrowseId;
        }
        details = ConditionDetails(details, input);
        return PlanTooltip.Customize(title, details ?? string.Empty, null, 0, id, recipe.Id,
            input.IsCatalyst ? "tool" : "input", amount ?? input.Amount, 0, 0, 0, 0, input.IsLiquid, index,
            isCatalyst: input.IsCatalyst, isRequirement: input.MatchesAny);
    }

    private readonly Dictionary<RecipeIngredient, IReadOnlyList<CatalogItem>> _requirementPreviews = new();
    private int _requirementPreviewRevision = -1;

    private CatalogItem? RequirementPreview(RecipeIngredient ingredient)
    {
        if (_requirementPreviewRevision != _catalog.Revision)
        {
            _requirementPreviewRevision = _catalog.Revision;
            _requirementPreviews.Clear();
        }
        if (!_requirementPreviews.TryGetValue(ingredient, out var candidates))
        {
            candidates = _catalog.GetMatchingItems(ingredient);
            _requirementPreviews.Add(ingredient, candidates);
        }
        return candidates.Count == 0 ? null : candidates[RecipeGridLayout.CandidateIndex(_candidateCycleStep, candidates.Count)];
    }

    private void DrawItemSprite(Rect rect, string id, CatalogItem? item, string? fallback,
        RecipeIngredient? ingredient = null, Sprite? overrideIcon = null, bool liquid = false, string? missingFrame = null)
    {
        if (Event.current.type != EventType.Repaint) return;
        var icon = overrideIcon ? overrideIcon : item?.Icon;
        var tint = item?.IconTint ?? Color.white;
        if (!icon && ingredient?.MatchesAny == true && IsRequirementBrowseId(id, ingredient) && RequirementPreview(ingredient) is { } preview)
        {
            icon = preview.Icon;
            tint = preview.IconTint;
        }
        if (!icon && (liquid || ingredient?.IsLiquid == true || item?.IsLiquid == true || id.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase)))
            icon = Catalog.LoadDroplet();
        if (missingFrame == null) DrawSprite(rect, icon, tint, fallback);
        else if (!TryDrawSprite(rect, icon, tint)) NeiSkin.OrderTerminalFrame(rect, missingFrame);
    }

    private static bool IsRequirementBrowseId(string id, RecipeIngredient ingredient) =>
        SameId(id, ingredient.BrowseId) || id.StartsWith("quality:", StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith("tag:", StringComparison.OrdinalIgnoreCase);

    private static bool CanGiveSlot(bool source, string id, CatalogItem? item, int button, bool shift, bool alt) =>
        CanGiveSlot(source, id, item, button, shift, alt, cheatMode: true) && NeiActions.CanGive;

    internal static bool CanGiveSlot(bool source, string id, CatalogItem? item, int button, bool shift, bool alt, bool cheatMode) =>
        source && cheatMode && (button == 0 || button == 1) && !shift && !alt &&
        item is { Kind: CatalogItemKind.Item or CatalogItemKind.Liquid, IsVirtual: false } &&
        !id.StartsWith("recipe/", StringComparison.Ordinal);

    private void GiveSlot(CatalogItem item, int button, string source, double? bookmarkQuantity = null, bool inventoryOnly = false,
        BookmarkItemData? itemData = null)
    {
        // Catalog, history and item bookmarks stay interactive beside the inspector.
        if (PlayerCamera.main && PlayerCamera.main.dragItem) return;
        if (inventoryOnly)
        {
            if (button == 1 || bookmarkQuantity is null or > 0)
                Status(NeiActions.GiveBookmarkSlot(item, button, bookmarkQuantity, _spawnAmount.Value, itemData));
            return;
        }
        if (!NeiActions.TryHandleGiveFromSlot(item, button, false, _spawnAmount.Value, bookmarkQuantity,
                out int amount, out var error, out int dropped, out bool submitted, itemData)) return;
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("item.action", $"phase=give source={NeiDiagnostics.Value(source)} id={NeiDiagnostics.Value(item.Id)} kind={item.Kind} liquid={item.IsLiquid} button={button} amount={amount}");
        if (error != null)
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.CaptureAction("item.give", $"result=error id={NeiDiagnostics.Value(item.Id)} amount={amount} error={NeiDiagnostics.Value(error)} dropped={dropped} submitted={submitted}");
            Status(error);
        }
        else
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.CaptureAction("item.give", $"result=success id={NeiDiagnostics.Value(item.Id)} amount={amount} dropped={dropped} submitted={submitted} mode={NeiActions.Mode}");
            if (submitted) Status(L("item.give_submitted"));
            else if (item.IsLiquid)
                Status(dropped > 0 ? L("item.liquid_dropped", dropped) : L("item.liquid_given"));
            else Status(dropped > 0 ? L("item.given_dropped", dropped) : L("item.given"));
        }
    }

    private static void DrawSprite(Rect rect, Sprite? sprite, Color tint, string? fallback)
    {
        if (!TryDrawSprite(rect, sprite, tint) && fallback != null)
            NeiSkin.Label(rect, fallback.Length == 0 ? "?" : fallback.Substring(0, 1).ToUpperInvariant(), TextAnchor.MiddleCenter, true);
    }

    private static bool TryDrawSprite(Rect rect, Sprite? sprite, Color tint)
    {
        if (Event.current.type != EventType.Repaint || !sprite || !sprite!.texture) return false;
        var tex = sprite.texture;
        Rect src;
        try
        {
            // textureRect is the only safe UV source for a rectangular sprite. Unity
            // throws for tight/rotated atlas entries; sprite.rect is in source-image
            // coordinates and would sample an unrelated tile from the packed texture.
            src = sprite.textureRect;
        }
        catch (UnityException) { return false; }
        if (src.width <= 0 || src.height <= 0) return false;

        var ratio = Mathf.Min(rect.width / src.width, rect.height / src.height);
        float w = src.width * ratio, h = src.height * ratio;
        var dst = new Rect(rect.center.x - w / 2, rect.center.y - h / 2, w, h);
        var originalColor = GUI.color;
        try
        {
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(dst, tex, new Rect(src.x / tex.width, src.y / tex.height, src.width / tex.width, src.height / tex.height), true);
        }
        finally { GUI.color = originalColor; }
        return true;
    }
}
