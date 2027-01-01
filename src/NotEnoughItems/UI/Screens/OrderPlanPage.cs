using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private BookmarkChainBalanceResult? _orderPlan;
    private IReadOnlyList<BookmarkChainBalanceEntry> _orderRoute = Array.Empty<BookmarkChainBalanceEntry>();
    private int _orderCatalogRevision, _orderQuantity;
    private bool _shortageBookFull;
    private long _orderBatches;
    private bool _orderAutoMaterials;
    private string? _orderStartBlock;
    private int _orderStartBlockEntry = -1;

    private void ClearOrderPlan()
    {
        StopPlanning();
        _lastOrderInputs = null;
        _orderPlan = null;
        _orderRoute = Array.Empty<BookmarkChainBalanceEntry>();
        _orderQuantity = 0;
        _orderBatches = 0;
        _shortageBookFull = false;
        _orderPreview.Reset();
    }

    private RecipePatternLibrary QueryPatterns => _orderPatterns ??= RecipePatternLibrary.ReadSnapshot(RecipePatternLibrary.LocalDirectory);

    internal bool AcceptsApiRequest => AcceptsMiddleOrder && !SearchFocused && (!ModalOpen || OrderTerminalVisible && OrderTerminalAtHome);

    internal string? EncodeApiPattern(string id, Recipe? producer, bool replace)
    {
        if (producer == null || !producer.Outputs.Any(output => output.Amount > 0 && SameId(output.BrowseId, id)))
            return "invalid_producer";
        var producers = _catalog.GetRecipesProducing(id);
        if (!producers.Contains(producer) || producers.Any(other => !ReferenceEquals(other, producer) &&
            SameId(other.Source, producer.Source) && SameId(other.Id, producer.Id))) return "invalid_producer";
        var library = QueryPatterns;
        if (library.Issues.Count != 0) return "library_unavailable";
        if (library.Find(id) is { } existing)
        {
            if (ReferenceEquals(existing.Resolve(_catalog), producer)) return null;
            if (!replace) return "pattern_exists";
        }
        if (!library.TrySave(producer, id, out _)) return "write_failed";
        _replacePatternKey = null;
        return null;
    }

    internal string? ChangeApiPattern(string id, bool? manualOnly)
    {
        var library = QueryPatterns;
        if (library.Issues.Count != 0) return "library_unavailable";
        if (library.Find(id) == null) return "missing_pattern";
        bool saved = manualOnly.HasValue ? library.TrySetManualOnly(id, manualOnly.Value, out _) : library.TryDelete(id, out _);
        if (!saved) return "write_failed";
        if (manualOnly != false && SameId(_selectedPattern, id)) _selectedPattern = null;
        if (manualOnly != false && SameId(_patternToReveal, id)) _patternToReveal = null;
        _replacePatternKey = null;
        return null;
    }

    internal IReadOnlyList<OrderPattern> GetOrderPatterns() => Array.AsReadOnly(
        QueryPatterns.Patterns.Select(pattern => new OrderPattern(pattern, _catalog)).ToArray());

    private string? PatternBlock(RecipePattern? pattern) => pattern == null ? "missing_pattern" :
        pattern.ManualOnly ? "manual_only" : pattern.Resolve(_catalog) == null ? "unresolved_pattern" : null;

    internal OrderPlan? PreviewOrder(string id, int quantity, out string? reason)
    {
        var library = QueryPatterns;
        var pattern = library.Find(id);
        reason = PatternBlock(pattern);
        if (reason != null || pattern == null) return null;
        var review = BuildOrderPlan(library, pattern.OutputId, quantity);
        return new OrderPlan(pattern.OutputId, quantity, review.Plan, review.Block, review.AutoMaterials, review.BlockedEntry);
    }

    internal string? RequestOrder(string id, int quantity, OrderRequestPage page)
    {
        if (!AcceptsApiRequest) return "busy";
        // Match normal mode entry's reload, but do not replace an existing view on rejection.
        var library = _orderMode ? _orderPatterns : RecipePatternLibrary.ReadSnapshot(
            _orderPatterns?.DirectoryPath ?? RecipePatternLibrary.LocalDirectory);
        var pattern = library.Find(id);
        var block = PatternBlock(pattern);
        if (block != null)
        {
            if (page != OrderRequestPage.Interactive || block == "manual_only") return block;
            if (!CanChooseOrderRecipe(id)) return "no_producer";
        }
        var review = page == OrderRequestPage.Review ? BuildOrderPlan(library, pattern!.OutputId, quantity) : null;
        bool returnToTerminal = _orderMode && page == OrderRequestPage.Interactive;
        if (!_orderMode)
        {
            _orderPatterns = library;
            SwitchOrderMode("api", reloadPatterns: false);
        }
        if (block != null) OpenOrderChoice(id, "api", pattern, choose: true, quantity);
        else OpenResolvedOrder(pattern!, quantity, "api", review);
        if (returnToTerminal) _returnToOrderTerminal = true;
        return null;
    }

    private void RefreshOrderPlan(string id, int quantity) => CalculateOrderPlan(id, quantity, "preview");

    private void ShowOrderReview(string id, int quantity)
    {
        _orderPage = OrderPage.Plan;
        _orderTextRect = default;
        _skipFocusFrame = true;
        OrderApi.Previewed(id, quantity, _orderPlan!, _orderStartBlock, _orderAutoMaterials, _orderStartBlockEntry);
    }

    private sealed class OrderReview(BookmarkChainBalanceResult plan, IReadOnlyList<BookmarkChainBalanceEntry> route,
        long batches, string? block, int blockedEntry, bool autoMaterials, int carriedKinds, int nearbyKinds, int revision)
    {
        internal BookmarkChainBalanceResult Plan { get; } = plan;
        internal IReadOnlyList<BookmarkChainBalanceEntry> Route { get; } = route;
        internal long Batches { get; } = batches;
        internal string? Block { get; } = block;
        internal int BlockedEntry { get; } = blockedEntry;
        internal bool AutoMaterials { get; } = autoMaterials;
        internal int CarriedKinds { get; } = carriedKinds;
        internal int NearbyKinds { get; } = nearbyKinds;
        internal int Revision { get; } = revision;
    }

    private OrderReview BuildOrderPlan(RecipePatternLibrary library, string id, int quantity)
    {
        // Explicit actions only. Use the same two stock snapshots for planning and for the summary counts.
        var camera = PlayerCamera.main;
        var body = camera ? camera.body : null;
        var carried = NativeCraftStock.Quantities(body);
        var nearby = NativeCraftStock.Quantities(body, nearby: true);
        bool offline = body && body is not null && NativePlaySession.Detect(body).Offline;
        var plan = PatternOrderPlanner.Plan(_catalog, library, id, quantity, carried, out var route, nearby,
            _book != null ? PreferredMaterials : null, body && body is not null ? r => r.NativeRecipe is { } native &&
                (offline || native.index <= ushort.MaxValue) && body.skills.INT >= native.INT && _plugin.CanOpenCrafting(native) : null);
        return ReviewAllocation(plan, route, body && !offline, carried.Count, nearby.Count, _catalog.Revision);
    }

    private OrderReview ReviewAllocation(BookmarkChainBalanceResult plan, IReadOnlyList<BookmarkChainBalanceEntry> route,
        bool multiplayer, int carriedKinds, int nearbyKinds, int revision)
    {
        long batches = plan.Steps.Sum(step => (long)step.Batches);
        int entry = -1;
        string? block = plan.Missing.Count != 0 ? "missing_materials" :
            plan.Diagnostics.Count != 0 ? "plan_diagnostics" : plan.Steps.Count == 0 ? "no_steps" :
            PatternOrderStartBlock(plan, out entry);
        bool autoMaterials = multiplayer && route.Any(row => row.PreferredIngredients?.Count > 0);
        return new OrderReview(plan, route, batches, block, entry, autoMaterials, carriedKinds, nearbyKinds, revision);
    }

    private void CalculateOrderPlan(string id, int quantity, string phase)
    {
        ApplyOrderPlan(id, quantity, phase, BuildOrderPlan(_orderPatterns, id, quantity));
    }

    private void ApplyOrderPlan(string id, int quantity, string phase, OrderReview review)
    {
        _orderPlan = review.Plan;
        _orderRoute = review.Route;
        _orderBatches = review.Batches;
        _orderStartBlockEntry = review.BlockedEntry;
        _orderStartBlock = review.Block;
        _orderAutoMaterials = review.AutoMaterials;
        _shortageBookFull = false;
        _orderCatalogRevision = review.Revision;
        _orderQuantity = quantity;
        _orderPreview.Reset();

        var plan = _orderPlan;
        if (NeiDiagnostics.Enabled && NeiDiagnostics.CaptureAction("order.plan", () =>
            FormattableString.Invariant($"phase={phase} {OrderIdentity(id, quantity)} revision={_orderCatalogRevision} carried_kinds={review.CarriedKinds} nearby_kinds={review.NearbyKinds} route={_orderRoute.Count} steps={plan.Steps.Count} batches={review.Batches} throttled={CraftBatchPolicy.FromSettings().Throttled(review.Batches)} inputs={plan.Inputs.Count} missing={plan.Missing.Count} diagnostics={plan.Diagnostics.Count} external_missing={plan.ExternalShortages.Count} startup_missing={plan.StartupShortages.Count} can_start={_orderStartBlock == null} reason={_orderStartBlock ?? "ready"} blocked_entry={_orderStartBlockEntry} auto_materials={_orderAutoMaterials}")))
            NeiDiagnostics.Dump("order.plan", OrderPlanRows(id, quantity, phase, plan), rowLimit: 6 * OrderDetailLimit);
    }

    private static string OrderIdentity(string id, int quantity) =>
        FormattableString.Invariant($"target={NeiDiagnostics.Value(id)} quantity={quantity}");

    // Independent caps keep a large material bill from hiding the steps or diagnostics. All rows
    // describe the planner's completed allocation; no lookup, inventory scan or UI text is needed.
    private const int OrderDetailLimit = 16;

    private static IEnumerable<string> OrderPlanRows(string id, int quantity, string phase, BookmarkChainBalanceResult plan)
    {
        const int perKind = OrderDetailLimit;
        string V(string? value) => NeiDiagnostics.Value(value);
        static string Conditions(RecipeIngredient? input) => input == null ? "" : FormattableString.Invariant(
            $" quality={NeiDiagnostics.Value(input.QualityId)} tag={NeiDiagnostics.Value(input.RequiredTag)} slot_amount={input.Amount} min_condition={input.MinimumCondition} no_max_condition={input.NoMaxCondition} ignored_item={NeiDiagnostics.Value(input.IgnoredItemId)}");
        string context = $"phase={phase} {OrderIdentity(id, quantity)}";
        for (int i = 0; i < Math.Min(plan.Missing.Count, perKind); i++)
        {
            var row = plan.Missing[i];
            yield return FormattableString.Invariant($"{context} kind=missing index={i} item={V(row.ItemId)} units={row.Quantity} tool={row.IsCatalyst} requirement={row.IsRequirement} slot={row.IngredientIndex}{Conditions(row.Ingredient)}");
        }
        for (int i = 0; i < Math.Min(plan.StartupShortages.Count, perKind); i++)
        {
            var row = plan.StartupShortages[i];
            yield return FormattableString.Invariant($"{context} kind=startup index={i} item={V(row.ItemId)} units={row.Quantity} tool={row.IsCatalyst} requirement={row.IsRequirement} slot={row.IngredientIndex}{Conditions(row.Ingredient)}");
        }
        for (int i = 0; i < Math.Min(plan.Diagnostics.Count, perKind); i++)
        {
            var issue = plan.Diagnostics[i];
            yield return FormattableString.Invariant($"{context} kind=diagnostic index={i} code={issue.Code} entry={issue.EntryIndex ?? -1} item={NeiDiagnostics.Value(issue.ItemId)} recipe={NeiDiagnostics.Value(issue.RecipeId)}");
        }
        int toolRows = 0, materialRows = 0;
        for (int i = 0; i < Math.Min(plan.Steps.Count, perKind); i++)
        {
            var step = plan.Steps[i];
            yield return FormattableString.Invariant($"{context} kind=step index={i} entry={step.EntryIndex} recipe={V(step.Recipe.Id)} batches={step.Batches} result={step.IsResult} inputs={step.Inputs.Count} outputs={step.Outputs.Count}");
            // Bound probing too, even for provider recipes with thousands of non-tool slots.
            for (int j = 0; j < Math.Min(step.Inputs.Count, 64) && (toolRows < perKind || materialRows < perKind); j++)
            {
                var slot = step.Inputs[j];
                string kind;
                if (slot.IsCatalyst && toolRows < perKind) { toolRows++; kind = "tool_slot"; }
                else if (!slot.IsCatalyst && slot.Ingredient?.MatchesAny == true && materialRows < perKind)
                { materialRows++; kind = "material_slot"; }
                else continue;
                yield return FormattableString.Invariant($"{context} kind={kind} entry={step.EntryIndex} slot={slot.IngredientIndex} item={V(slot.ItemId)} bill_id={V(slot.BillItemId)} requirement={slot.IsRequirement} stored={slot.AvailableQuantity - slot.PlannedSupply} planned={slot.PlannedSupply} missing={BookmarkChainStatus.ShortageOf(slot)}{Conditions(slot.Ingredient)}");
            }
        }
    }

    // Plain cancellation does not calculate, save, delete or start anything. Only the completed
    // Shift+left click requests a fresh stock snapshot for this order's material list.
    private ShortageSyncResult? CancelOrderPlan(string id, int quantity, bool saveShortages) =>
        CancelReviewedOrder(id, quantity, saveShortages ? BuildOrderPlan(_orderPatterns, id, quantity) : null);

    private ShortageSyncResult? CancelReviewedOrder(string id, int quantity, OrderReview? review)
    {
        bool saveShortages = review != null;
        ShortageSyncResult? result = null;
        if (review != null)
        {
            ApplyOrderPlan(id, quantity, "shiftcancel", review);
            result = OrderShortageBookmarks.Sync(_book, _group, id, quantity, _orderPlan!);
            if (result == ShortageSyncResult.Changed) SaveBookmarks();
        }
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.cancel", () =>
        {
            var counts = saveShortages ? _book.GetShortageCounts(id, quantity) : default;
            return $"phase={(saveShortages ? "shiftcancel" : "cancel")} {OrderIdentity(id, quantity)} bookmarks={result?.ToString() ?? "not_requested"} plan_kept={result == ShortageSyncResult.NoCapacity} group_concrete_rows={counts.Concrete} group_requirement_rows={counts.Requirements}";
        });
        if (result == ShortageSyncResult.NoCapacity)
        {
            _shortageBookFull = true;
            return result; // Leave the plan and the previous book intact so the player can retry or just cancel.
        }
        if (_returnToOrderTerminal && OrderTerminalVisible) ResetOrderView();
        else ExitOrderMode(saveShortages ? "shiftcancel" : "cancel");
        OrderApi.Cancelled(id, quantity);
        return result;
    }

    private string? OrderResultRecipeId(string id) => _orderPlan?.Steps.FirstOrDefault(step =>
        step.IsResult && step.Outputs.Any(output => SameId(output.ItemId, id)))?.Recipe.Id;

    private void DrawOrderPlanPage(Rect header, Rect body)
    {
        if (_orderPlan is not { } plan || _orderProduct is not { } id) { ResetOrderTerminal(); return; }
        var slot = new Rect(header.xMax - 30f, header.y, 30f, 30f);
        header.xMax = slot.x - 4f;
        OrderHeading(header, L("order.plan") + " - " + L(_orderPreview.Tree ? "plan.view.tree" : "plan.view.list"));
        bool liquid = _catalog.TryGetItem(id, out var item) && item.IsLiquid;
        var target = new SlotQuantity(_orderQuantity, liquid);
        NeiSkin.RecipeSlot(slot);
        DrawItemSprite(OrderTerminalSkin.Pad(slot, 4), id, item, null, liquid: liquid);
        NeiSkin.SlotLabels(slot, null, target, BookmarkSlotAlert.None, null);
        if (Event.current.type == EventType.Repaint)
        {
            RegisterItemTarget(slot, id, null, null);
            if (slot.Contains(Event.current.mousePosition))
            {
                var tip = PlanTooltip.Customize(Display(id), L(liquid ? "item.volume" : "chain.tip.quantity", target.FullText),
                    id, _orderQuantity, id, OrderResultRecipeId(id), "target", _orderQuantity, 0, 0, 0, 0, liquid);
                PlanHover(slot, tip.Title, tip.Details, item, null, null);
            }
        }

        Rect actions = new(body.x, body.yMax - 24f, body.width, 24f);
        bool complete = plan.Missing.Count == 0 && plan.Diagnostics.Count == 0 && plan.Steps.Count != 0;
        bool current = _orderCatalogRevision == _catalog.Revision;
        bool canStart = current && _orderStartBlock == null;
        string? reason = !current ? L("order.catalog_changed") :
            !complete ? L("order.plan_incomplete") : !canStart ? L("order.preview_only") : _orderAutoMaterials ? L("order.auto_materials") : null;
        if (current && CraftThrottleNotice(_orderBatches) is { } notice)
            reason = reason == null ? notice : reason + "\n" + notice;
        if (_shortageBookFull) reason = L("order.shortage.no_capacity") + (reason == null ? "" : "\n" + reason);
        float noteHeight = reason == null ? 0f : Mathf.Min(Mathf.Max(44f, body.height * .33f), NeiSkin.OptionsNoteHeight(reason, body.width) + 4f);
        var preview = Rect.MinMaxRect(body.x, body.y, body.xMax, actions.yMin - noteHeight - 4f);
        if (preview.height > 12f) DrawPlanPreview(preview, _orderPreview, plan);
        if (reason != null) NeiSkin.OptionsNote(new Rect(body.x, preview.yMax + 2f, body.width, noteHeight), reason);

        float half = (actions.width - 4f) * .5f;
        var cancel = new Rect(actions.x, actions.y, half, actions.height);
        bool saveShortages = Event.current.shift; // Read before Button consumes the left-button release.
        string cancelLabel = L(saveShortages ? "order.cancel_bookmark" : "order.cancel");
        if (NeiSkin.Button(cancel, cancelLabel, tooltip: L("order.cancel_hint")))
        {
            if (saveShortages) QueueOrder(id, _orderQuantity, "shiftcancel");
            else CancelOrderPlan(id, _orderQuantity, false);
            return;
        }
        var start = new Rect(actions.xMax - half, actions.y, half, actions.height);
        if (reason != null && start.Contains(Event.current.mousePosition)) Tip(reason);
        if (NeiDiagnostics.Enabled && !canStart && Event.current.type == EventType.MouseDown && Event.current.button == 0 &&
            start.Contains(Event.current.mousePosition))
            LogOrderStartRejected(id, _orderQuantity, "disabled", current ? _orderStartBlock! : "catalog_changed", current ? _orderStartBlockEntry : -1);
        if (!NeiSkin.Button(start, L("order.start"), canStart)) return;
        QueueOrder(id, _orderQuantity, "confirm");
    }

    private bool ConfirmOrderPlan(string id, int quantity, BookmarkChainBalanceResult approved) =>
        ConfirmReviewedOrder(id, quantity, approved, BuildOrderPlan(_orderPatterns, id, quantity));

    private bool ConfirmReviewedOrder(string id, int quantity, BookmarkChainBalanceResult approved, OrderReview review)
    {
        var oldRoute = _orderRoute;
        bool oldAutoMaterials = _orderAutoMaterials;
        ApplyOrderPlan(id, quantity, "confirm", review);
        var fresh = _orderPlan!;
        string? block = _orderStartBlock ?? (_orderAutoMaterials != oldAutoMaterials ? "auto_materials_changed" :
            !SameOrderPlan(approved, oldRoute, fresh, _orderRoute) ? "plan_changed" : null);
        if (block != null)
        {
            LogOrderStartRejected(id, quantity, "review", block, _orderStartBlockEntry);
            return false;
        }
        StartPatternOrder(id, quantity, fresh, _orderRoute);
        return true;
    }

    private static void LogOrderStartRejected(string id, int quantity, string stage, string reason, int entry = -1)
    {
        NeiDiagnostics.CaptureAction("order.start", () => FormattableString.Invariant(
            $"phase=rejected {OrderIdentity(id, quantity)} stage={stage} reason={reason} entry={entry}"));
    }

    // No serialized/display-name comparison: two methods or ingredient choices can look identical.
    // Compare the execution order and material allocations the player actually approved; unrelated stock changes don't matter.
    private static bool SameOrderPlan(BookmarkChainBalanceResult before, IReadOnlyList<BookmarkChainBalanceEntry> oldRoute,
        BookmarkChainBalanceResult after, IReadOnlyList<BookmarkChainBalanceEntry> newRoute)
    {
        if (before.Steps.Count != after.Steps.Count || !SameAmounts(before.Results, after.Results) ||
            !SameAmounts(before.Inputs, after.Inputs) || !SameAmounts(before.Surplus, after.Surplus) ||
            !before.Links.Select(Edge).SequenceEqual(after.Links.Select(Edge))) return false;
        for (int i = 0; i < before.Steps.Count; i++)
        {
            var a = before.Steps[i]; var b = after.Steps[i];
            if (a.EntryIndex != b.EntryIndex || (uint)a.EntryIndex >= (uint)oldRoute.Count || (uint)b.EntryIndex >= (uint)newRoute.Count ||
                !ReferenceEquals(a.Recipe, b.Recipe) || a.Batches != b.Batches || a.IsResult != b.IsResult ||
                !SameAmounts(a.Inputs, b.Inputs) || !SameAmounts(a.Outputs, b.Outputs)) return false;
            var oldEntry = oldRoute[a.EntryIndex]; var newEntry = newRoute[b.EntryIndex];
            if (!SameId(oldEntry.Id, newEntry.Id) || !ReferenceEquals(newEntry.Recipe, b.Recipe) ||
                (oldEntry.PreferredIngredients?.Count ?? 0) != (newEntry.PreferredIngredients?.Count ?? 0) ||
                oldEntry.PreferredIngredients?.Any(p => newEntry.PreferredIngredients == null ||
                    !newEntry.PreferredIngredients.TryGetValue(p.Key, out var value) || !SameId(value, p.Value)) == true) return false;
        }
        return true;

        static (int?, int?, string, double, bool) Edge(BookmarkChainBalanceLink link) =>
            (link.ProducerEntryIndex, link.ConsumerEntryIndex, link.ItemId, link.Quantity, link.FromCarried);
        static bool SameAmounts(IReadOnlyList<BookmarkChainBalanceAmount> a, IReadOnlyList<BookmarkChainBalanceAmount> b) =>
            a.Select(AmountKey).SequenceEqual(b.Select(AmountKey));
        static (string, int, double, double, double, double) AmountKey(BookmarkChainBalanceAmount m) =>
            (m.ItemId, m.IngredientIndex, m.Quantity, m.NetQuantity, m.AvailableQuantity, m.PlannedSupply);
    }
}
