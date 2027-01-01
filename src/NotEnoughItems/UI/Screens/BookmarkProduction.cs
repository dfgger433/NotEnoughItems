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
        if (!ShowLeft || DialogOpen || !_left.Contains(pointer)) return false;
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
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.Write("craft.entry", $"phase=click top_up={topUp} group={NeiDiagnostics.Value(group)} cell={(cell == null ? "none" : NeiDiagnostics.Value(cell.Id))} producing={_producing} frame={Time.frameCount}");
        if (group == null) return false;
        if (cell is { IsMissingItem: true }) { Status(MissingBookmarkDetails(cell.Id)); return true; }
        if (_book.IsCollapsed(_group, group)) cell = null;
        var camera = PlayerCamera.main;
        if (!camera || !camera.body || !_plugin.OverlayActive) return false;
        if (!BookmarkCraftSurfaceAvailable)
        {
            if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.entry", "phase=stop reason=surface_unavailable");
            Status(L("bookmark.craft.open_panel_first"));
            return true;
        }
        bool backpack = _plugin.IsNativeInventory;
        if (_producing)
        {
            if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.entry", "phase=stop reason=order_running");
            Status(L("bookmark.craft.order_running"));
            return true;
        }
        var entries = BookmarkGroupEntries(group);
        var route = _book.IsChainEnabled(_group, group) ? ChainEntries(group) : entries.Select(BalanceEntry).ToArray();
        int revision = _catalog.Revision;
        if (NeiDiagnostics.Enabled)
        {
            NeiDiagnostics.Write("craft.entry", $"phase=route group={NeiDiagnostics.Value(group)} entries={entries.Length} backpack={backpack} top_up={topUp} catalog_revision={revision}");
            NeiDiagnostics.Dump("craft.entry.inventory", NeiDiagnostics.Inventory(camera));
            NeiDiagnostics.Dump("craft.entry.route", route.Select((entry, index) =>
                $"index={index} id={NeiDiagnostics.Value(entry.Id)} quantity={entry.Quantity} recipe={(entry.Recipe == null ? "none" : NeiDiagnostics.Value(entry.Recipe.Id))} show_recipe={entry.ShowRecipe} preferred_ingredients={(entry.PreferredIngredients?.Count ?? 0)} preferred_recipe={entry.PreferredRecipe}"));
        }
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
                    route = route.ToArray();
                    var selectedEntry = route[target.Value];
                    route[target.Value] = new BookmarkChainBalanceEntry(cell.Id, selectedEntry.Quantity, recipe,
                        selectedEntry.ShowRecipe, selectedEntry.PreferredIngredients, selectedEntry.PreferredRecipe)
                        { PreferredOutputs = selectedEntry.PreferredOutputs };
                }
            }
            else
            {
                var consumer = cell.Ingredient >= 0 ? BookmarkedRecipe(cell.Entry.Id) : null;
                var input = consumer?.Inputs[cell.Ingredient];
                bool Produces(BookmarkChainBalanceEntry entry) => entry.Recipe?.Outputs.Any(output =>
                    SameId(output.BrowseId, cell.Id) && (input == null || OutputMatches(input, output))) == true;
                var preferred = FavoriteForProduct(cell.Id);
                target = preferred == null ? -1 : Array.FindIndex(route, entry => ReferenceEquals(entry.Recipe, preferred) && Produces(entry));
                if (target < 0) target = Array.FindIndex(route, Produces);
            }
            if (target < 0 || route[target.Value].Recipe == null)
            {
                if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.entry", $"phase=stop reason=no_producer target={(target.HasValue ? target.Value : -1)} cell={NeiDiagnostics.Value(cell.Id)}");
                Status(L("bookmark.craft.no_producer"));
                return true;
            }
            if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.entry", $"phase=target_selected target={target.Value} cell={NeiDiagnostics.Value(cell.Id)} ingredient={cell.Ingredient}");
        }
        if (target is int selected && !_book.IsChainEnabled(_group, group))
        {
            // Independent recipe bookmarks do not implicitly run neighboring recipes.
            route = new[] { route[selected] };
            target = 0;
            if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.entry", "phase=route_reduced reason=chain_disabled entries=1 target=0");
        }
        if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.entry", $"phase=order_start group={NeiDiagnostics.Value(group)} target={(target.HasValue ? target.Value : -1)} route_count={route.Length} backpack={backpack} top_up={topUp}");
        var body = camera.body;
        var favorites = PreferredMaterials;
        StartCraftJob(camera, revision, route, backpack, topUp, favorites, PlanOrder, fromBookmarks: true);
        return true;

        BookmarkChainBalanceResult PlanOrder(bool offline)
        {
            if (NeiDiagnostics.Enabled)
            {
                NeiDiagnostics.Write("craft.plan", $"phase=invoke offline={offline} target={(target.HasValue ? target.Value : -1)} top_up={topUp} route_count={route.Length}");
                NeiDiagnostics.Dump("craft.plan.inventory", NeiDiagnostics.Inventory(camera));
            }
            var result = BookmarkChainBalance.PlanCraft(_catalog, route, target, topUp, NativeCraftStock.Quantities(body),
                favorites, NativeCraftStock.Quantities(body, nearby: true));
            if (CraftThrottleNotice(result.Steps.Sum(step => (long)step.Batches), offline) is { } notice) Status(notice);
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.Write("craft.plan", $"phase=return offline={offline} steps={result.Steps.Count} missing={result.Missing.Count} diagnostics={result.Diagnostics.Count}");
            return result;
        }
    }

    private string? CraftThrottleNotice(long batches, bool offline)
    {
        var policy = CraftBatchPolicy.FromSettings();
        if (!policy.Throttled(batches)) return null;
        return policy.Fast && offline
            ? L("bookmark.craft.fast_storage") : L("bookmark.craft.throttled", batches, policy.Rate);
    }

    // Return the first failed gate, without calling any game or recipe predicate a second time for logs.
    private string? PatternOrderStartBlock(BookmarkChainBalanceResult plan, out int entry)
    {
        entry = -1;
        var camera = PlayerCamera.main;
        if (!camera || !camera.body) return "no_player";
        if (!camera.body.alive) return "not_alive";
        if (!camera.body.conscious) return "not_conscious";
        if (_producing) return "order_running";
        if (!_plugin.OverlayActive) return "overlay_inactive";
        if (_plugin.NativePointerActive) return "native_pointer";
        if (plan.Missing.Count != 0) return "missing_materials";
        if (plan.Diagnostics.Count != 0) return "plan_diagnostics";
        if (plan.Steps.Count == 0) return "no_steps";
        var visible = GameSurface.VisibleCrafts();
        foreach (var step in plan.Steps)
        {
            entry = step.EntryIndex;
            if (step.Recipe.NativeRecipe is not { } native) return "non_native_recipe";
            if (!(camera.body.skills.INT >= native.INT)) return "insufficient_int";
            if (!visible.Contains(native)) return "recipe_unavailable";
        }
        entry = -1;
        return null;
    }

    private void StartPatternOrder(string id, int quantity, BookmarkChainBalanceResult plan, IReadOnlyList<BookmarkChainBalanceEntry> route)
    {
        int entry = -1;
        string? block = !OrderTerminalVisible ? "terminal_hidden" : PatternOrderStartBlock(plan, out entry);
        if (block != null) { LogOrderStartRejected(id, quantity, "start", block, entry); return; }
        var camera = PlayerCamera.main;
        if (!camera || !camera.body) { LogOrderStartRejected(id, quantity, "start", "no_player"); return; }
        int revision = _catalog.Revision;
        bool backpack = _plugin.IsNativeInventory && !_plugin.DebugRequireCraftingPanel;
        // Opening the native panel resets the view, including the draft's return destination.
        bool returnToTerminal = _returnToOrderTerminal;
        if (!backpack && !_plugin.OpenCraftingForOrder(plan.Steps[0].Recipe.NativeRecipe!))
        {
            LogOrderStartRejected(id, quantity, "start", "native_menu_unavailable", plan.Steps[0].EntryIndex);
            Status(L("bookmark.craft.native_menu_unavailable"));
            return;
        }
        ExitOrderMode("start");
        NeiDiagnostics.CaptureAction("order.start", () => FormattableString.Invariant(
            $"phase=handoff {OrderIdentity(id, quantity)} surface={(backpack ? "backpack" : "crafting_panel")} revision={revision} steps={plan.Steps.Count}"));
        StartCraftJob(camera, revision, route, backpack, false, PreferredMaterials, _ => plan, fromBookmarks: false,
            patternRequest: plan.Results.FirstOrDefault(), returnToTerminal: returnToTerminal);
    }

    // Both entry points use the same execution gates and cancellation rules.
    private void StartCraftJob(PlayerCamera camera, int revision, IReadOnlyList<BookmarkChainBalanceEntry> route,
        bool backpack, bool topUp, IReadOnlyCollection<string> favorites, Func<bool, BookmarkChainBalanceResult> planOrder,
        bool fromBookmarks, BookmarkChainBalanceAmount? patternRequest = null, bool returnToTerminal = false)
    {
        int generation = _productionContext;
        string page = _group;
        var body = camera.body;
        var surface = backpack ? camera.radialMenu.gameObject : camera.craftingPanel;
        var world = WorldGeneration.world;
        var session = returnToTerminal ? NativePlaySession.Detect(body) : default;
        _producing = true;
        _plugin.StartCoroutine(Run());

        bool ContextValid()
        {
            int currentRevision;
            try { currentRevision = _catalog.Revision; }
            catch { currentRevision = -1; }
            bool valid = generation == _productionContext && (!fromBookmarks || _group == page && ShowLeft) && !ModalOpen && _bookmarkDrag == null &&
                camera && PlayerCamera.main == camera && camera.body == body && WorldGeneration.world == world &&
                currentRevision == revision && _plugin.OverlayActive && !_plugin.NativePointerActive &&
                (backpack ? _plugin.IsNativeInventory && camera.radialMenu && camera.radialMenu.gameObject == surface :
                    _plugin.IsCrafting && camera.craftingPanel == surface);
            if (!valid && NeiDiagnostics.Enabled)
                NeiDiagnostics.TryCapture("craft.context", () => $"valid=false generation={generation}/{_productionContext} page={NeiDiagnostics.Value(page)} group={NeiDiagnostics.Value(_group)} show_left={ShowLeft} modal={ModalOpen} dragging={_bookmarkDrag != null} camera_same={ReferenceEquals(PlayerCamera.main, camera)} body_same={camera && ReferenceEquals(camera.body, body)} world_same={ReferenceEquals(WorldGeneration.world, world)} revision={currentRevision}/{revision} overlay={_plugin.OverlayActive} pointer={_plugin.NativePointerActive} backpack={backpack}");
            return valid;
        }

        // Use the selected output, not every coproduct of the recipe. Recheck the live
        // library at each batch, without reading the file again while crafting.
        bool ManualOnly(BookmarkChainBalanceStep step) =>
            QueryPatterns.RequiresManualCraft(route[step.EntryIndex].Id, step.Recipe, _catalog);

        IEnumerator Run()
        {
            if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.entry", $"phase=coroutine_start from_bookmarks={fromBookmarks} page={NeiDiagnostics.Value(page)} route_count={route.Count}");
            bool restoreTerminal = false;
            var job = BookmarkCrafting.Execute(planOrder, Status, ContextValid, route, backpack, topUp, favorites, ManualOnly, patternRequest,
                returnToTerminal ? () => restoreTerminal = true : null);
            try
            {
                while (true)
                {
                    bool more;
                    try { more = job.MoveNext(); }
                    catch (Exception error)
                    {
                        if (NeiDiagnostics.Enabled)
                        {
                            NeiDiagnostics.Write("craft.entry", $"phase=exception type={NeiDiagnostics.Value(error.GetType().FullName)} message={NeiDiagnostics.Value(error.GetBaseException().Message)}");
                            NeiDiagnostics.Dump("craft.entry.inventory.exception", NeiDiagnostics.Inventory(camera));
                        }
                        _plugin.LogCraftFailure(error);
                        Status(L("bookmark.craft.native_stopped"));
                        break;
                    }
                    if (!more) break;
                    yield return job.Current;
                }
            }
            finally
            {
                (job as IDisposable)?.Dispose();
                _producing = false;
                if (NeiDiagnostics.Enabled)
                {
                    NeiDiagnostics.Write("craft.entry", "phase=coroutine_end producing=false");
                    NeiDiagnostics.Dump("craft.entry.inventory.end", NeiDiagnostics.Inventory(camera));
                }
            }

            // A modal invalidates the running job. Only restore it after the last receipt and cleanup.
            if (!restoreTerminal || !ContextValid() || SearchFocused || world.generatingWorld ||
                !session.Matches(NativePlaySession.Detect(body))) yield break;
            if (backpack) RestoreOrderTerminal();
            else _plugin.ReturnToOrderBackpack(camera, session);
        }
    }

    internal void RestoreOrderTerminal()
    {
        if (!_producing && !ModalOpen && !SearchFocused && _bookmarkDrag == null)
            SwitchOrderMode("complete", reloadPatterns: false);
    }

    private bool OutputMatches(RecipeIngredient input, RecipeOutput output) => input.IsLiquid == output.IsLiquid &&
        (output.IsLiquid || (output.Condition >= input.MinimumCondition && (!input.NoMaxCondition || output.Condition < .991f))) &&
        (input.MatchesAny ? _catalog.TryGetItem(output.BrowseId, out var item) && input.Matches(item) : SameId(output.BrowseId, input.BrowseId));


}
