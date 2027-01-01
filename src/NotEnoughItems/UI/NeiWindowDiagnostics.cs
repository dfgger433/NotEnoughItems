using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private bool _debugSnapshotRequested;
    private bool _debugCatalogSnapshotRequested;
    private bool _debugCatalogForceRequested;
    private int _debugCatalogRevision = -1;
    private string? _debugCatalogLastError;

    /// <summary>Requests one bounded diagnostic snapshot on the next safe update.</summary>
    internal void RequestDebugSnapshot()
    {
        _debugSnapshotRequested = true;
        _debugCatalogSnapshotRequested = true;
        _debugCatalogForceRequested = true;
    }

    /// <summary>Writes the pending window context between GUI events.</summary>
    internal void FlushDebugSnapshot()
    {
        if (!_debugSnapshotRequested || !NeiDiagnostics.Enabled) return;
        bool complete = NeiDiagnostics.TryCapture("window.context", DescribeDebugContext);
        if (complete) complete = NeiDiagnostics.Dump("api.snapshot", NeiApi.Describe(), rowLimit: 4096);
        if (complete) complete = NeiDiagnostics.Dump("bookmarks.entries", BookmarkRows(), rowLimit: 4096);
        if (complete) complete = NeiDiagnostics.Dump("bookmarks.pages", BookmarkPageRows(), rowLimit: 4096);
        if (complete) complete = NeiDiagnostics.Dump("bookmarks.favorites", BookmarkFavoriteRows(), rowLimit: 4096);
        if (complete) _debugSnapshotRequested = false;
    }

    private void WriteDebugCatalogSnapshotIfRequested()
    {
        if (!_debugCatalogSnapshotRequested || !NeiDiagnostics.Enabled) return;
        try
        {
            // These are normalized immutable catalog records. Do not access Unity object fields here.
            var items = _catalog.Items;
            var recipes = _catalog.Recipes;
            var categories = _catalog.RecipeCategories;
            int revision = _catalog.Revision;
            if (revision == _debugCatalogRevision && !_debugCatalogForceRequested)
            {
                _debugCatalogSnapshotRequested = false;
                return;
            }
            bool complete = NeiDiagnostics.TryCapture("catalog", () => $"snapshot_revision={revision} items={items.Count} recipes={recipes.Count} categories={categories.Count}");
            if (complete) complete = NeiDiagnostics.Dump("catalog.items", items.Select(DescribeCatalogItem), rowLimit: 4096);
            if (complete) complete = NeiDiagnostics.Dump("catalog.recipes", recipes.Select(DescribeRecipe), rowLimit: 4096);
            if (complete) complete = NeiDiagnostics.Dump("catalog.categories", categories.Select(DescribeRecipeCategory), rowLimit: 4096);
            if (!complete) return;
            _debugCatalogRevision = revision;
            _debugCatalogForceRequested = false;
            _debugCatalogSnapshotRequested = false;
            _debugCatalogLastError = null;
        }
        catch (Exception error)
        {
            string message = error.GetBaseException().Message;
            if (!string.Equals(_debugCatalogLastError, message, StringComparison.Ordinal))
            {
                _debugCatalogLastError = message;
                NeiDiagnostics.Write("catalog", "snapshot_failed error=" + NeiDiagnostics.Value(message));
            }
        }
    }

    private string DescribeDebugContext()
    {
        string property = _propertyQuery == null ? "null" :
            $"quality={NeiDiagnostics.Value(_propertyQuery.QualityId)} tag={NeiDiagnostics.Value(_propertyQuery.RequiredTag)} liquid={_propertyQuery.IsLiquid}";
        string lookup = string.Join(",", _lookupContents.Select(NeiDiagnostics.Value));
        string recent = string.Join(",", _recent.Select(NeiDiagnostics.Value));
        return $"surface={NeiDiagnostics.Value(_plugin.IsCrafting ? "crafting" : _plugin.IsNativeInventory ? "inventory" : "terminal")}" +
            $" open={_open} options={_options} tree={_treeOpen} return_to_tree={_returnToTree} groups={_groups} layout_editing={_layoutEditing}" +
            $" bookmarks_visible={_bookmarksVisible} group={NeiDiagnostics.Value(_group)} edit_group_present={!string.IsNullOrEmpty(_editGroup)}" +
            $" item={NeiDiagnostics.Value(_item)} usage={_usage} method={NeiDiagnostics.Value(_method)}" +
            $" selected_recipe={NeiDiagnostics.Value(_selectedRecipeBookmark)} selected_ingredient={_selectedRecipeIngredient} expanded_requirement={_expandedRequirement}" +
            $" recipe_index={_recipeIndex} recipe_scroll={FormatVector(_recipeScroll)} lookup_ids=[{lookup}]" +
            $" property=[{property}] property_page={_propertyPage} property_matches={_propertyMatches.Count}" +
            $" tree_page={NeiDiagnostics.Value(_treePage)} tree_group={NeiDiagnostics.Value(_treeGroup)} tree_view={_treeView} tree_step={_treeStep}" +
            $" tree_search_present={_treeQuery.Length > 0} tree_search_length={_treeQuery.Length}" +
            $" order_mode={_orderMode} order_page={_orderPage} order_target={NeiDiagnostics.Value(_orderProduct)}" +
            $" order_awaiting_pattern={NeiDiagnostics.Value(_awaitingOrderPattern)} order_patterns={_orderPatterns?.Patterns.Count ?? 0} order_load_issues={_orderPatterns?.Issues.Count ?? 0}" +
            $" order_plan_quantity={_orderQuantity} order_steps={_orderPlan?.Steps.Count ?? 0} order_shortages={_orderPlan?.Missing.Count ?? 0} order_preview_can_start={_orderPlan != null && _orderStartBlock == null}" +
            $" options_tab={_optionsTab} option_menu={_openOptionMenu} option_scroll={_optionScroll}" +
            $" scale={_scale.ToString("0.###", CultureInfo.InvariantCulture)}" +
            $" catalog_page={_page} bookmark_page={_bookmarkPage} recent_ids=[{recent}]" +
            $" search_focused={_searchFocused} focused_control={NeiDiagnostics.Value(_focusSearch)}" +
            $" catalog_search_present={_query.Length > 0} catalog_search_length={_query.Length}" +
            $" catalog_quantity={_spawnAmount.Value} quantity_draft_present={!string.IsNullOrEmpty(_catalogQuantityDraft)}" +
            $" catalog_revision={_seenRevision} back_depth={_back.Count} lookup_count={_lookupContents.Length}" +
            $" filtered_count={_filtered.Count} browse_count={_sortedBrowseItems.Length} show_history={_showHistory.Value}" +
            $" show_grid={_showGrid.Value} show_inventory_grid={_showInventoryGrid.Value} sort={_catalogSort.Value}";
    }

    private IEnumerable<string> BookmarkRows()
    {
        foreach (BookmarkBook.Entry entry in _book.Entries)
        {
            string variants = string.Join(",", entry.Variants.OrderBy(pair => pair.Key)
                .Select(pair => pair.Key.ToString(CultureInfo.InvariantCulture) + "=" + NeiDiagnostics.Value(pair.Value)));
            string order = string.Join(",", entry.IngredientOrder.Select(value => value.ToString(CultureInfo.InvariantCulture)));
            yield return $"page={NeiDiagnostics.Value(entry.Page)} group={NeiDiagnostics.Value(entry.Group)} id={NeiDiagnostics.Value(entry.Id)}" +
                $" quantity={entry.Quantity} show_recipe={entry.ShowRecipe} show_quantity={entry.ShowQuantity}" +
                $" legacy_quantity={entry.LegacyRecipeQuantity} recipe_collapsed={entry.IsRecipeCollapsed}" +
                $" product={NeiDiagnostics.Value(entry.ProductId)} variants=[{variants}] ingredient_order=[{order}]";
        }
    }

    private IEnumerable<string> BookmarkPageRows()
    {
        foreach (string page in _book.PageNames.OrderBy(value => value, StringComparer.Ordinal))
        {
            yield return $"page={NeiDiagnostics.Value(page)} entries={_book.Page(page).Count()}" +
                $" compact={_book.IsCompact(page)} chain={_book.IsChainEnabled(page)} collapsed={_book.IsCollapsed(page)}";
            foreach (string group in _book.Page(page).Select(entry => entry.Group).Where(value => value.Length > 0)
                .Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal))
                yield return $"page={NeiDiagnostics.Value(page)} group={NeiDiagnostics.Value(group)}" +
                    $" entries={_book.Page(page).Count(entry => entry.Group == group)}" +
                    $" compact={_book.IsCompact(page, group)} chain={_book.IsChainEnabled(page, group)} collapsed={_book.IsCollapsed(page, group)}";
        }
    }

    private IEnumerable<string> BookmarkFavoriteRows()
    {
        foreach (string favorite in _book.Favorites)
            yield return "favorite_recipe=" + NeiDiagnostics.Value(favorite);
        foreach (string favorite in _book.FavoriteMaterials)
            yield return "favorite_material=" + NeiDiagnostics.Value(favorite);
        foreach (var route in _book.FavoriteRoutes)
            yield return $"favorite_route product={NeiDiagnostics.Value(route.Key)} recipe={NeiDiagnostics.Value(route.Value)}";
    }

    private static string DescribeCatalogItem(CatalogItem item)
    {
        string tags = string.Join(",", item.Tags.Select(value => NeiDiagnostics.Value(value)));
        string qualities = string.Join(",", item.Qualities.Where(value => value != null)
            .Select(value => NeiDiagnostics.Value(value.id) + ":" + value.amount.ToString(CultureInfo.InvariantCulture)));
        Color color = item.IconColor;
        return $"id={NeiDiagnostics.Value(item.Id)} browse_id={NeiDiagnostics.Value(item.BrowseId)}" +
            $" name={NeiDiagnostics.Value(item.DisplayName)} description={NeiDiagnostics.Value(item.Description)}" +
            $" category={NeiDiagnostics.Value(item.CategoryId)} kind={item.Kind} virtual={item.IsVirtual}" +
            $" liquid={item.IsLiquid} visible={item.IsCatalogVisible} source={NeiDiagnostics.Value(item.Source)}" +
            $" icon_present={item.Icon != null} native_info_present={item.NativeItemInfo != null}" +
            $" icon_color=({color.r.ToString("0.###", CultureInfo.InvariantCulture)},{color.g.ToString("0.###", CultureInfo.InvariantCulture)}" +
            $",{color.b.ToString("0.###", CultureInfo.InvariantCulture)},{color.a.ToString("0.###", CultureInfo.InvariantCulture)})" +
            $" tags=[{tags}] qualities=[{qualities}]";
    }

    private static string DescribeRecipe(Recipe recipe)
    {
        string inputs = string.Join(";", recipe.Inputs.Select(input =>
            $"id={NeiDiagnostics.Value(input.ItemId)} browse_id={NeiDiagnostics.Value(input.BrowseId)} amount={input.Amount.ToString(CultureInfo.InvariantCulture)}" +
            $" liquid={input.IsLiquid} catalyst={input.IsCatalyst} consumed={input.IsConsumed} any={input.MatchesAny}" +
            $" quality={NeiDiagnostics.Value(input.QualityId)} min_condition={input.MinimumCondition.ToString(CultureInfo.InvariantCulture)}" +
            $" no_max_condition={input.NoMaxCondition} ignored={NeiDiagnostics.Value(input.IgnoredItemId)}" +
            $" name={NeiDiagnostics.Value(input.DisplayName)} tag={NeiDiagnostics.Value(input.RequiredTag)}"));
        string outputs = string.Join(";", recipe.Outputs.Select(output =>
            $"id={NeiDiagnostics.Value(output.ItemId)} browse_id={NeiDiagnostics.Value(output.BrowseId)} amount={output.Amount}" +
            $" liquid={output.IsLiquid} condition={output.Condition.ToString(CultureInfo.InvariantCulture)} name={NeiDiagnostics.Value(output.DisplayName)}"));
        return $"id={NeiDiagnostics.Value(recipe.Id)} category={NeiDiagnostics.Value(recipe.CategoryId)}" +
            $" name={NeiDiagnostics.Value(recipe.Name)} description={NeiDiagnostics.Value(recipe.Description)}" +
            $" source={NeiDiagnostics.Value(recipe.Source)} machine={NeiDiagnostics.Value(recipe.MachineId)}" +
            $" native={recipe.IsNative} native_index={recipe.NativeIndex} visible={recipe.IsVisible} known={recipe.IsKnown} made_before={recipe.HasMadeBefore}" +
            $" repair={recipe.IsRepair} intelligence={recipe.Intelligence} inputs=[{inputs}] outputs=[{outputs}]";
    }

    private static string DescribeRecipeCategory(RecipeCategory category) =>
        $"id={NeiDiagnostics.Value(category.Id)} name={NeiDiagnostics.Value(category.Name)}" +
        $" machine={NeiDiagnostics.Value(category.MachineId)} description={NeiDiagnostics.Value(category.Description)}" +
        $" source={NeiDiagnostics.Value(category.Source)}";

    private static string FormatVector(UnityEngine.Vector2 value) =>
        $"({value.x.ToString("0.###", CultureInfo.InvariantCulture)},{value.y.ToString("0.###", CultureInfo.InvariantCulture)})";
}
