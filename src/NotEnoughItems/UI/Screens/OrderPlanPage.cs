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
    private bool _orderCanStart, _orderOverLimit, _orderAutoMaterials;

    private void ClearOrderPlan()
    {
        _orderPlan = null;
        _orderRoute = Array.Empty<BookmarkChainBalanceEntry>();
        _orderQuantity = 0;
        _orderPreview.Reset();
    }

    private void RefreshOrderPlan(string id, int quantity)
    {
        // Take both snapshots together, only on explicit navigation, refresh or confirmation (never per repaint).
        var camera = PlayerCamera.main;
        var body = camera ? camera.body : null;
        _orderPlan = PatternOrderPlanner.Plan(_catalog, _orderPatterns, id, quantity,
            NativeCraftStock.Quantities(body), out _orderRoute, NativeCraftStock.Quantities(body, nearby: true));
        _orderOverLimit = _orderPlan.Steps.Sum(step => (long)step.Batches) > BookmarkCrafting.OrderLimit;
        _orderCanStart = !_orderOverLimit && _orderPlan.Missing.Count == 0 && _orderPlan.Diagnostics.Count == 0 &&
            _orderPlan.Steps.Count > 0 && CanStartPatternOrder(_orderPlan);
        _orderAutoMaterials = body && body is not null && _orderRoute.Any(entry => entry.PreferredIngredients?.Count > 0) &&
            !NativePlaySession.Detect(body).Offline;
        _orderCatalogRevision = _catalog.Revision;
        _orderQuantity = quantity;
        _orderPreview.Reset();
    }

    private void DrawOrderPlanPage(Rect body)
    {
        if (_orderPlan is not { } plan || _orderProduct is not { } id) { ResetOrderTerminal(); return; }
        var slot = new Rect(body.x, body.y, 30f, 30f);
        bool liquid = _catalog.TryGetItem(id, out var item) && item.IsLiquid;
        ItemSlot(slot, id, diagram: true, interactive: false);
        OrderHeading(new Rect(slot.xMax + 7f, body.y, body.width - 37f, slot.height),
            L("order.target", Display(id), new SlotQuantity(_orderQuantity, liquid).FullText));

        Rect actions = new(body.x, body.yMax - 24f, body.width, 24f);
        bool complete = plan.Missing.Count == 0 && plan.Diagnostics.Count == 0 && plan.Steps.Count != 0;
        bool current = _orderCatalogRevision == _catalog.Revision;
        bool canStart = current && _orderCanStart;
        string? reason = !current ? L("order.catalog_changed") : _orderOverLimit ? L("order.batch_limit", BookmarkCrafting.OrderLimit) :
            !complete ? L("order.plan_incomplete") : !canStart ? L("order.preview_only") : _orderAutoMaterials ? L("order.auto_materials") : null;
        float noteHeight = reason == null ? 0f : Mathf.Min(44f, NeiSkin.OptionsNoteHeight(reason, body.width) + 4f);
        var preview = Rect.MinMaxRect(body.x, slot.yMax + 5f, body.xMax, actions.yMin - noteHeight - 4f);
        if (preview.height > 12f) DrawPlanPreview(preview, _orderPreview, plan);
        if (reason != null) NeiSkin.OptionsNote(new Rect(body.x, preview.yMax + 2f, body.width, noteHeight), reason);

        float half = (actions.width - 4f) * .5f;
        if (NeiSkin.Button(new Rect(actions.x, actions.y, half, actions.height), L("order.refresh")))
        { RefreshOrderPlan(id, _orderQuantity); return; }
        var start = new Rect(actions.xMax - half, actions.y, half, actions.height);
        if (reason != null && start.Contains(Event.current.mousePosition)) Tip(reason);
        if (!NeiSkin.Button(start, L("order.start"), canStart)) return;

        var oldRoute = _orderRoute;
        bool oldAutoMaterials = _orderAutoMaterials;
        RefreshOrderPlan(id, _orderQuantity);
        var fresh = _orderPlan!;
        if (!_orderCanStart || _orderAutoMaterials != oldAutoMaterials || !SameOrderPlan(plan, oldRoute, fresh, _orderRoute))
        {
            Status(L("order.review_changes"));
            return;
        }
        StartPatternOrder(fresh, _orderRoute);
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
