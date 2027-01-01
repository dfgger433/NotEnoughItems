using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private OrderInputs? _lastOrderInputs;
    private PlanningJob? _pendingOrder;

    private sealed class OrderInputs
    {
        internal readonly string Id;
        internal readonly int Quantity, Revision;
        internal readonly IReadOnlyList<RecipePattern> Patterns;
        internal readonly OrderPlanningData Data;
        internal readonly CraftStock Carried, Nearby;
        internal readonly OrderStockChecks StockChecks = new();
        internal readonly HashSet<string> Favorites;
        internal readonly HashSet<Recipe>? Allowed;
        internal readonly bool Multiplayer;
        private readonly Body? _body;

        internal OrderInputs(NeiWindow window, string id, int quantity, OrderInputs? previous)
        {
            Id = id;
            Quantity = quantity;
            Revision = window._catalog.Revision;
            Patterns = window._orderPatterns.Patterns;
            Data = previous != null && previous.Revision == Revision && ReferenceEquals(previous.Patterns, Patterns)
                ? previous.Data : new OrderPlanningData(window._catalog, Patterns);
            Favorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (window._book != null) Favorites.UnionWith(window.PreferredMaterials);
            var camera = PlayerCamera.main;
            _body = camera ? camera.body : null;
            Carried = NativeCraftStock.Quantities(_body);
            Nearby = NativeCraftStock.Quantities(_body, nearby: true);
            if (!_body || _body == null) return;
            Multiplayer = !NativePlaySession.Detect(_body).Offline;
            var visible = GameSurface.VisibleCrafts();
            Allowed = Data.Recipes.Where(r => r.NativeRecipe is { } native && visible.Contains(native) &&
                (!Multiplayer || native.index <= ushort.MaxValue) && _body.skills.INT >= native.INT).ToHashSet();
        }

        internal bool Matches(OrderInputs? previous) => previous != null && ReferenceEquals(Data, previous.Data) &&
            Id == previous.Id && Quantity == previous.Quantity && ReferenceEquals(_body, previous._body) &&
            Multiplayer == previous.Multiplayer && Favorites.SetEquals(previous.Favorites) &&
            (Allowed == null ? previous.Allowed == null : previous.Allowed != null && Allowed.SetEquals(previous.Allowed)) &&
            previous.StockChecks.Matches(previous.Carried, Carried) && previous.StockChecks.Matches(previous.Nearby, Nearby);
    }

    // The worker publishes only a completed allocation. OnGUI owns cancellation, validation,
    // events and all game actions; a discarded job has no callback into the window.
    private sealed class PlanningJob(OrderInputs inputs, string phase)
    {
        internal readonly OrderInputs Inputs = inputs;
        internal readonly string Phase = phase;
        internal readonly CancellationTokenSource Stop = new();
        internal readonly Stopwatch Timer = Stopwatch.StartNew();
        internal BookmarkChainBalanceResult? Plan;
        internal IReadOnlyList<BookmarkChainBalanceEntry> Route = Array.Empty<BookmarkChainBalanceEntry>();
        internal Exception? Error;
        internal volatile bool Done;

        internal async Task RunAsync()
        {
            var token = Stop.Token;
            try
            {
                Plan = await Task.Run(() => PatternOrderPlanner.Calculate(Inputs.Data, Inputs.Id, Inputs.Quantity,
                    Inputs.Carried, out Route, Inputs.Nearby, Inputs.Favorites, Inputs.Allowed == null ? null : Inputs.Allowed.Contains,
                    token, Inputs.StockChecks), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { Error = error; }
            finally { Done = true; }
        }
    }

    private void StopPlanning()
    {
        if (_pendingOrder is not { } job) return;
        _pendingOrder = null;
        if (!job.Done) job.Stop.Cancel();
        job.Stop.Dispose();
    }

    private void QueueOrder(string id, int quantity, string phase)
    {
        if (_pendingOrder != null) return;
        var watch = Stopwatch.StartNew();
        var inputs = new OrderInputs(this, id, quantity, _lastOrderInputs);
        bool reuse = inputs.Matches(_lastOrderInputs) && _orderPlan != null;
        NeiDiagnostics.CaptureAction("order.timing", () =>
            $"phase={phase} {OrderIdentity(id, quantity)} snapshot_ms={watch.ElapsedMilliseconds} reuse={reuse}");
        if (reuse)
        {
            FinishPlanning(inputs, phase, _orderPlan!, _orderRoute);
            return;
        }
        // Jobs may still be unwinding after cancellation. Only completed data may be reused.
        _lastOrderInputs = null;
        _pendingOrder = new PlanningJob(inputs, phase);
        _ = _pendingOrder.RunAsync();
    }

    private void DrawPendingOrder(Rect header, Rect body, PlanningJob job)
    {
        OrderHeading(header, L("order.plan"));
        NeiSkin.OptionsNote(new Rect(body.x, body.center.y - 36f, body.width, 48f), L("order.calculating"));
        if (NeiSkin.Button(new Rect(body.x, body.yMax - 24f, body.width, 24f), L("order.cancel")))
        {
            StopPlanning();
            return;
        }
        if (Event.current.type == EventType.Repaint && job.Done) CompletePlanning(job);
    }

    private void CompletePlanning(PlanningJob job)
    {
        if (!ReferenceEquals(_pendingOrder, job) || !job.Done) return;
        StopPlanning();
        var inputs = job.Inputs;
        NeiDiagnostics.CaptureAction("order.timing", () =>
            $"phase={job.Phase} {OrderIdentity(inputs.Id, inputs.Quantity)} elapsed_ms={job.Timer.ElapsedMilliseconds} error={job.Error?.GetType().Name ?? "none"}");
        if (job.Plan == null) { Status(L("order.calculation_failed")); return; }
        if (_orderProduct != inputs.Id || !TryOrderQuantity(_orderAmount, out int quantity) || quantity != inputs.Quantity ||
            _catalog.Revision != inputs.Revision || !ReferenceEquals(_orderPatterns.Patterns, inputs.Patterns))
        {
            Status(L("order.catalog_changed"));
            return;
        }
        if (job.Phase != "preview" && !new OrderInputs(this, inputs.Id, quantity, inputs).Matches(inputs))
        {
            if (job.Phase == "confirm") LogOrderStartRejected(inputs.Id, quantity, "snapshot", "inputs_changed");
            Status(L("order.review_changes"));
            return;
        }
        // A cache hit takes a fresh snapshot but does not collect the worker's stock dependencies.
        _lastOrderInputs = inputs;
        FinishPlanning(inputs, job.Phase, job.Plan, job.Route);
    }

    private void FinishPlanning(OrderInputs inputs, string phase, BookmarkChainBalanceResult plan,
        IReadOnlyList<BookmarkChainBalanceEntry> route)
    {
        string id = inputs.Id;
        int quantity = inputs.Quantity;
        var review = ReviewAllocation(plan, route, inputs.Multiplayer, inputs.Carried.Count, inputs.Nearby.Count, inputs.Revision);
        if (phase == "preview")
        {
            ApplyOrderPlan(id, quantity, phase, review);
            ShowOrderReview(id, quantity);
        }
        else if (phase == "confirm")
        {
            if (!ConfirmReviewedOrder(id, quantity, _orderPlan!, review)) Status(L("order.review_changes"));
        }
        else if (phase == "shiftcancel")
        {
            var result = CancelReviewedOrder(id, quantity, review);
            if (result is ShortageSyncResult.Changed or ShortageSyncResult.Unchanged && _book.GetShortagePage(id, quantity) is { } page)
            {
                var counts = _book.GetShortageCounts(id, quantity);
                bool liquid = _catalog.TryGetItem(id, out var item) && item.IsLiquid;
                Status(L("order.bookmark.saved", page == BookmarkBook.DefaultPage ? L("bookmark.page.default") : page,
                    Display(id), new SlotQuantity(quantity, liquid).FullText, counts.Concrete + counts.Requirements));
            }
        }
    }
}
