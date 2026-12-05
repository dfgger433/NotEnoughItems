using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    // A request owns a snapshot of a particular page, catalog and game surface.
    // Invalidate it even if the player closes and reopens the same page between batches.
    private int _productionContext;
    private bool _producing;

    private bool BookmarkCraftSurfaceAvailable =>
        _plugin.IsCrafting || (_plugin.IsNativeInventory && !_plugin.DebugRequireCraftingPanel);

    internal bool OpenBookmarkInCrafting(Vector2 pointer)
    {
        pointer /= _scale;
        if (!ShowLeft || _options || !_left.Contains(pointer)) return false;
        var cell = _bookmarkCells.Find(hit => hit.Rect.Contains(pointer)).Cell;
        if (cell == null || !cell.Entry.IsRecipe) return false;
        if (BookmarkedRecipe(cell.Entry.Id)?.NativeRecipe is { } native && _plugin.OpenCrafting(native)) _open = false;
        else Status(L("bookmark.craft.native_menu_unavailable"));
        return true;
    }

    internal bool HandleBookmarkCraft(Vector2 pointer, bool topUp)
    {
        pointer /= _scale;
        if (!ShowLeft || ModalOpen || _bookmarkDrag != null || !_left.Contains(pointer)) return false;
        var cell = _bookmarkCells.Find(hit => hit.Rect.Contains(pointer)).Cell;
        string? group = cell?.Entry.Group ?? _bookmarkHeaders.Find(hit => hit.Rect.Contains(pointer)).Group;
        if (group == null && _bookmarkNavigation.Contains(pointer)) group = string.Empty;
        if (group == null) return false;
        if (_book.IsCollapsed(_group, group)) cell = null;
        var camera = PlayerCamera.main;
        if (!camera || !camera.body || !_plugin.OverlayActive) return false;
        if (!BookmarkCraftSurfaceAvailable)
        {
            Status(L("bookmark.craft.open_panel_first"));
            return true;
        }
        bool backpack = _plugin.IsNativeInventory;
        if (_producing)
        {
            Status(L("bookmark.craft.order_running"));
            return true;
        }
        var entries = BookmarkGroupEntries(group);
        var route = entries.Select(BalanceEntry).ToArray();
        int? target = null;
        if (cell != null)
        {
            // An ingredient slot refers to its own producer, not the consumer recipe it is drawn on.
            if (cell.Ingredient < 0 && cell.Entry.IsRecipe)
            {
                target = Array.IndexOf(entries, cell.Entry);
                if (target >= 0 && route[target.Value].Recipe is { } recipe && recipe.Outputs.Any(o => SameId(o.BrowseId, cell.Id)))
                {
                    // For a co-product slot, top up the pointed-at product, not the first output.
                    var selectedEntry = route[target.Value];
                    route[target.Value] = new BookmarkChainBalanceEntry(cell.Id, selectedEntry.Quantity, recipe,
                        selectedEntry.ShowRecipe, selectedEntry.PreferredIngredients, selectedEntry.PreferredRecipe);
                }
            }
            else
            {
                var consumer = cell.Ingredient >= 0 ? BookmarkedRecipe(cell.Entry.Id) : null;
                var input = consumer?.Inputs[cell.Ingredient];
                target = Array.FindIndex(route, entry => entry.Recipe?.Outputs.Any(output =>
                    SameId(output.BrowseId, cell.Id) && (input == null || OutputMatches(input, output))) == true);
            }
            if (target < 0 || route[target.Value].Recipe == null)
            {
                Status(L("bookmark.craft.no_producer"));
                return true;
            }
        }
        if (target is int selected && !_book.IsChainEnabled(_group, group))
        {
            // Independent recipe bookmarks do not implicitly run neighboring recipes.
            route = new[] { route[selected] };
            target = 0;
        }
        int generation = _productionContext;
        string page = _group;
        var body = camera.body;
        var surface = backpack ? camera.radialMenu.gameObject : camera.craftingPanel;
        var world = WorldGeneration.world;
        int revision = _catalog.Revision;
        var favorites = PreferredMaterials;
        _producing = true;
        _plugin.StartCoroutine(Run());
        return true;

        bool ContextValid() => generation == _productionContext && _group == page && ShowLeft && !ModalOpen && _bookmarkDrag == null &&
            camera && PlayerCamera.main == camera && camera.body == body && WorldGeneration.world == world &&
            _catalog.Revision == revision && _plugin.OverlayActive && !_plugin.NativePointerActive &&
            (backpack ? _plugin.IsNativeInventory && camera.radialMenu && camera.radialMenu.gameObject == surface :
                _plugin.IsCrafting && camera.craftingPanel == surface);

        bool OpenPanel(global::Recipe recipe)
        {
            if (!ContextValid() || !_plugin.OpenCraftingForOrder(recipe)) return false;
            // The intentional surface switch resets the view. Bind the same order
            // to that panel so later user-initiated changes still cancel it.
            generation = _productionContext;
            surface = camera.craftingPanel;
            backpack = false;
            return ContextValid();
        }

        BookmarkChainBalanceResult PlanOrder(bool offline) => BookmarkChainBalance.PlanCraft(_catalog,
            BookmarkCrafting.RouteForSession(route, offline), target, topUp, NativeCraftStock.Quantities(body),
            offline ? favorites : null, NativeCraftStock.Quantities(body, nearby: true));

        IEnumerator Run()
        {
            var job = BookmarkCrafting.Execute(PlanOrder, Status, ContextValid, OpenPanel, route, backpack, topUp, favorites);
            try
            {
                while (true)
                {
                    bool more;
                    try { more = job.MoveNext(); }
                    catch (Exception error)
                    {
                        _plugin.LogCraftFailure(error);
                        Status(L("bookmark.craft.native_stopped"));
                        break;
                    }
                    if (!more) break;
                    yield return job.Current;
                }
            }
            finally { (job as IDisposable)?.Dispose(); _producing = false; }
        }
    }

    private bool OutputMatches(RecipeIngredient input, RecipeOutput output) => input.IsLiquid == output.IsLiquid &&
        (output.IsLiquid || (output.Condition >= input.MinimumCondition && (!input.NoMaxCondition || output.Condition < .991f))) &&
        (input.MatchesAny ? _catalog.TryGetItem(output.BrowseId, out var item) && input.Matches(item) : SameId(output.BrowseId, input.BrowseId));


}
