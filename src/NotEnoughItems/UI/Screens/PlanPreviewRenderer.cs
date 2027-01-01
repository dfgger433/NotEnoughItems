using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private sealed class PlanCard(BookmarkChainBalanceAmount amount, string title, string note,
        string[] lines, BookmarkSlotAlert alert, string search = "", string? condition = null, SlotDecoration? decoration = null)
    {
        internal readonly BookmarkChainBalanceAmount Amount = amount;
        internal readonly string Title = title, Note = SlotDecoration.Append(note, decoration?.Details) ?? "", Search = title + "\n" + amount.ItemId + "\n" + search;
        internal readonly string? Badge = decoration?.Badge;
        internal readonly string[] Lines = lines;
        internal readonly string? Condition = condition;
        internal readonly BookmarkSlotAlert Alert = alert;
    }

    // One instance per owning screen. The order review never resolves entry indices against saved bookmarks.
    private sealed class PlanPreviewState
    {
        internal bool Tree, Panning, DragThumb, Chinese, SortAmount, Descending, ExternalOnly;
        internal float GrabOffset;
        internal int Issue, MatchIndex = -1;
        internal Vector2 Scroll;
        internal BookmarkChainBalanceResult? Plan;
        internal PlanPreviewModel Model = null!;
        internal PlanCard[] Materials = Array.Empty<PlanCard>(), Nodes = Array.Empty<PlanCard>();
        internal int[] VisibleMaterials = Array.Empty<int>(), Matches = Array.Empty<int>();
        internal bool[] Highlight = Array.Empty<bool>();
        internal string? Query;
        internal string Search = "";
        internal string[] Counts = Array.Empty<string>();
        internal (string Message, string Details)[] Issues = Array.Empty<(string, string)>();
        internal readonly PlanTreeCanvas Canvas = new();

        internal void Reset()
        {
            Plan = null;
            Tree = Panning = DragThumb = false;
            Scroll = Vector2.zero;
            Search = "";
            Canvas.Reset();
        }

        internal void Select(bool tree)
        {
            if (Tree == tree) return;
            Tree = tree;
            Panning = DragThumb = false;
            Scroll = Vector2.zero;
            Canvas.CancelPress();
            Query = null;
        }
    }

    private bool DrawPlanModes(Rect bar, PlanPreviewState state, bool active)
    {
        float w = (bar.width - 3) / 2;
        if (NeiSkin.Tab(new Rect(bar.x, bar.y, w, bar.height), L("plan.view.list"), active && !state.Tree))
        { state.Select(false); return true; }
        if (NeiSkin.Tab(new Rect(bar.x + w + 3, bar.y, w, bar.height), L("plan.view.tree"), active && state.Tree))
        { state.Select(true); return true; }
        return false;
    }

    internal static (bool Tree, string Icon, string Label) PlanViewTarget(bool currentTree) => currentTree
        ? (false, "order_view_list", "plan.view.list")
        : (true, "order_view_tree", "plan.view.tree");

    private void DrawPlanPreview(Rect bounds, PlanPreviewState state, BookmarkChainBalanceResult plan)
    {
        PreparePlanPreview(state, plan);
        var bar = new Rect(bounds.x, bounds.y, bounds.width, 22);
        var toggle = new Rect(bar.xMax - bar.height, bar.y, bar.height, bar.height);
        var target = PlanViewTarget(state.Tree);
        if (OrderTerminalSkin.Tool(toggle, bar.height / 18, target.Icon, L("plan.view.switch", L(target.Label))))
        {
            state.Select(target.Tree);
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.CaptureAction("order.view", () => $"phase=switch target={NeiDiagnostics.Value(_orderProduct)} quantity={_orderQuantity} view={(state.Tree ? "tree" : "list")}");
        }
        bar.xMax = toggle.x - 3;
        _orderTextRect = state.Tree ? DrawTreeTools(bar, state) : DrawReportTools(bar, state);
        state.Search = DrawSearchInput(_orderTextRect, state.Search, L("chain.tree.search_hint"), OrderSearchControl);
        bounds.yMin += 26;
        if (state.Issues.Length > 0 && bounds.height >= 51)
        {
            bar = new Rect(bounds.x, bounds.y, bounds.width, 21);
            state.Issue = Math.Clamp(state.Issue, 0, state.Issues.Length - 1);
            if (state.Issues.Length > 1)
            {
                if (NeiSkin.IconButton(new Rect(bar.xMax - 43, bar.y, 20, 20), "previous", L("chain.tree.plan_notes")))
                    state.Issue = Wrap(state.Issue - 1, state.Issues.Length);
                if (NeiSkin.IconButton(new Rect(bar.xMax - 21, bar.y, 20, 20), "next", L("chain.tree.plan_notes")))
                    state.Issue = Wrap(state.Issue + 1, state.Issues.Length);
                bar.width -= 46;
            }
            var issue = state.Issues[state.Issue];
            NeiSkin.Label(bar, issue.Message, color: UpstreamAccentInk);
            if (bar.Contains(Event.current.mousePosition)) Tip(issue.Message, issue.Details);
            bounds.yMin += 24;
        }
        DrawPlanBody(bounds, state, state.Search, bookmark: false);
    }

    private Rect DrawReportTools(Rect bar, PlanPreviewState state)
    {
        float u = bar.height / 18;
        var direction = new Rect(bar.xMax - bar.height, bar.y, bar.height, bar.height);
        var sort = new Rect(direction.x - bar.height - 2, bar.y, bar.height, bar.height);
        if (OrderTerminalSkin.Tool(sort, u, state.SortAmount ? "order_sort_yield" : "order_sort_name",
            L(state.SortAmount ? "plan.view.sort_amount" : "order.sort_name")))
        {
            state.Descending = state.SortAmount = !state.SortAmount;
            state.Query = null;
        }
        if (OrderTerminalSkin.Tool(direction, u, state.Descending ? "order_sort_descending" : "order_sort_ascending",
            L(state.Descending ? "order.sort_descending" : "order.sort_ascending")))
        {
            state.Descending = !state.Descending;
            state.Query = null;
        }
        bar.xMax = sort.x - 3;
        return bar;
    }

    private void PreparePlanPreview(PlanPreviewState state, BookmarkChainBalanceResult plan, BookmarkChainStatus? status = null)
    {
        if (ReferenceEquals(state.Plan, plan) && state.Chinese == _plugin.Chinese) return;
        bool newPlan = !ReferenceEquals(state.Plan, plan);
        // Publish the cache key only after both views and the canvas are complete.
        var model = new PlanPreviewModel(plan, status, state.ExternalOnly);
        var materials = model.Materials.Select(row =>
        {
            var a = row.Amount;
            bool order = state == _orderPreview;
            string[] lines = PlanAmounts(a, row.Stored, row.Craft, row.Missing, row.Startup, order ? row.Batches : 0, compact: order);
            string note = string.Join("\n", order ? PlanAmounts(a, row.Stored, row.Craft, row.Missing, row.Startup, row.Batches) : lines);
            if (row.Startup > 1e-7) note += "\n" + L("plan.view.startup_hint");
            if (a.IsCatalyst) note = L(state.ExternalOnly ? "plan.view.fast_tool" : "bookmark.retained_tool") + "\n" + note;
            var alert = row.Missing > 1e-7 ? BookmarkSlotAlert.Missing :
                row.Startup > 1e-7 ? BookmarkSlotAlert.BlockedUpstream : BookmarkSlotAlert.None;
            return new PlanCard(a, TreeName(a), note, lines, alert, note, row.Condition ?? InputConditions.Caption(a.Ingredient), row.Decoration);
        }).ToArray();
        var nodes = model.Nodes.Select(node =>
        {
            var a = node.Amount;
            var role = node.Role;
            string name = TreeName(a), units = TreeQty(a, node.Quantity);
            if (role == PlanPreviewModel.Kind.Craft && model.Status.ForEntry(node.Step) is { } source)
            {
                var row = PreviewStepRow(model.Status, source);
                return new PlanCard(a, row.Title, row.Note + "\n" + name + "  ×" + units,
                    Array.Empty<string>(), node.Alert, L("plan.view.craft", units), decoration: node.Decoration);
            }
            if (role != PlanPreviewModel.Kind.Request)
                return new PlanCard(a, name, L(role == PlanPreviewModel.Kind.Missing ? "plan.view.missing" : "plan.view.stored", units),
                    Array.Empty<string>(), node.Alert);
            string quantity = (node.Goal ? L("chain.tree.product") + "  ·  " : "") + L("chain.tip.quantity", units);
            var lines = PlanAmounts(a, node.Stored, node.Craft, node.Missing);
            string note = string.Join("\n", new[] { quantity }.Concat(lines));
            if (a.IsCatalyst) note = L("bookmark.retained_tool") + "\n" + note;
            return new PlanCard(a, name, note, lines, node.Alert, condition: node.Condition ?? InputConditions.Caption(a.Ingredient), decoration: node.Decoration);
        }).ToArray();
        var counts = model.Nodes.Select(node => TreeCount(node.Role == PlanPreviewModel.Kind.Craft &&
            model.Status.ForEntry(node.Step) is { } source ? source.Step.Batches : node.Quantity)).ToArray();
        // One actionable shortage per requirement instead of one identical warning per
        // slot. Preserve the original per-step diagnostics for execution and the API.
        var requirements = plan.Missing.Where(a => a.IsRequirement).ToArray();
        var issues = plan.Diagnostics.Where(d => requirements.Length == 0 || d.Code != BookmarkChainDiagnosticCode.RequirementUnresolved)
            .Select(d => (d.DisplayMessage(_plugin.Chinese), d.ItemId + "  " + d.RecipeId))
            .Concat(requirements.Select(a => (L("plan.view.missing", TreeAmountTitle(a)), L("order.plan_incomplete")))).ToArray();
        if (newPlan) { state.Issue = 0; state.Canvas.Reset(); }
        state.Canvas.Layout(model.Nodes);
        state.Model = model;
        state.Materials = materials;
        state.Nodes = nodes;
        state.Counts = counts;
        state.Issues = issues;
        state.Query = null;
        state.Matches = Array.Empty<int>();
        state.MatchIndex = -1;
        state.Chinese = _plugin.Chinese;
        state.Plan = plan;
    }

    private string[] PlanAmounts(BookmarkChainBalanceAmount amount, double stored, double craft, double missing, double startup = 0,
        long batches = 0, bool compact = false)
    {
        string Units(double n) => compact && n >= 10000 ? TreeCount(n) + (amount.IsLiquid ? "mL" : "") : TreeQty(amount, n);
        var lines = new List<string>(4);
        if (stored > 1e-7) lines.Add(L("plan.view.stored", Units(stored)));
        if (missing > 1e-7) lines.Add(L("plan.view.missing", Units(missing)));
        if (startup > 1e-7) lines.Add(L("plan.view.startup", Units(startup)));
        if (craft > 1e-7) lines.Add(L("plan.view.craft", Units(craft)));
        if (batches > 0) lines.Add(L("plan.view.batches", compact ? TreeCount(batches) : batches.ToString()));
        return lines.ToArray();
    }

    private static void FilterPlan(PlanPreviewState state, string query, bool bookmark)
    {
        if (state.Query == query) return;
        state.Query = query;
        bool Matches(PlanCard card) => card.Search.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        if (state.Tree)
        {
            state.Highlight = state.Nodes.Select(card => query.Length != 0 && Matches(card)).ToArray();
            state.Matches = Enumerable.Range(0, state.Nodes.Length).Where(i => state.Highlight[i]).ToArray();
            state.MatchIndex = -1;
            SelectTreeMatch(state, +1);
        }
        else
        {
            state.Scroll = Vector2.zero;
            state.DragThumb = state.Panning = false;
            var visible = Enumerable.Range(0, state.Materials.Length).Where(i => Matches(state.Materials[i]));
            if (!bookmark)
            {
                var rows = state.Model.Materials;
                double Quantity(int i) => rows[i].Stored + rows[i].Missing + rows[i].Craft + rows[i].Startup;
                var grouped = visible.OrderByDescending(i => rows[i].Missing > 1e-7).ThenByDescending(i => rows[i].Startup > 1e-7);
                if (state.SortAmount) grouped = grouped.ThenBy(i => state.Descending ? -Quantity(i) : Quantity(i));
                visible = state.Descending && !state.SortAmount ? grouped.ThenByDescending(i => state.Materials[i].Title) :
                    grouped.ThenBy(i => state.Materials[i].Title);
            }
            state.VisibleMaterials = visible.ToArray();
        }
    }

    private void DrawPlanBody(Rect viewport, PlanPreviewState state, string query, bool bookmark)
    {
        if (viewport.height <= 4 || viewport.width <= 22) return;
        FilterPlan(state, query.Trim(), bookmark);
        if (state.Tree ? state.Nodes.Length == 0 : state.VisibleMaterials.Length == 0)
        {
            NeiSkin.Text(viewport, L(query.Trim().Length > 0 ? "chain.tree.no_match" : bookmark ? "chain.tree.no_steps" : "plan.view.empty"));
            return;
        }
        if (state.Tree) { DrawCompactTree(viewport, state, bookmark); return; }

        // The plan uses its own panel scale; leave space for the terminal thumb, not a Unity skin scrollbar.
        float unit = Mathf.Min(2f, viewport.width / 40f, viewport.height / 22f);
        float width = viewport.width - TerminalScrollGeometry.LaneWidth * unit;
        var layout = new PlanMaterialLayout(width, IconScale, bookmark);
        var scroll = new TerminalScrollGeometry(viewport, layout.Height(state.VisibleMaterials.Length), unit);
        var visible = new Rect(viewport.x, viewport.y, width, viewport.height);
        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 2 && visible.Contains(e.mousePosition))
        { state.Panning = true; e.Use(); }
        if (state.Panning)
        {
            if (e.type == EventType.MouseDrag && e.button == 2) { state.Scroll -= e.delta; e.Use(); }
            else if (e.type == EventType.MouseUp && e.button == 2) { state.Panning = false; e.Use(); }
            else if (e.type == EventType.Repaint && !Input.GetMouseButton(2)) state.Panning = false;
        }
        DrawPlanScrollbar(viewport, scroll, layout.Pitch, state);
        GUI.BeginGroup(visible);
        string? lookup = null;
        bool usage = false;
        try
        {
            if (!bookmark) TerminalSkin.ReportGrid(new Rect(Vector2.zero, visible.size), layout, state.Scroll.y);
            int start = Math.Max(0, (int)(state.Scroll.y / layout.Pitch) * layout.Columns);
            int end = Math.Min(state.VisibleMaterials.Length, Mathf.CeilToInt((state.Scroll.y + visible.height) / layout.Pitch) * layout.Columns);
            for (int i = start; i < end; i++)
            {
                int index = state.VisibleMaterials[i];
                var card = state.Materials[index];
                var rect = layout.Cell(i, state.Scroll.y);
                var icon = bookmark ? DrawBookmarkMaterialCard(rect, layout.Slot, card) : layout.OrderIcon(rect);
                var amount = card.Amount;
                if (bookmark)
                {
                    NeiSkin.RecipeSlot(icon);
                    if (ChainSlotTint(card.Alert) is { } tint) NeiSkin.BookmarkTint(icon, tint);
                    NeiSkin.SlotAlert(icon, card.Alert);
                }
                else TerminalSkin.ReportAmounts(rect, icon, card.Lines, card.Alert);
                bool concrete = _catalog.TryGetItem(amount.ItemId, out var item);
                DrawItemSprite(bookmark ? OrderTerminalSkin.Pad(icon, 3) : icon, amount.ItemId, item, bookmark ? card.Title : "?",
                    amount.Ingredient, liquid: amount.IsLiquid);
                if (!string.IsNullOrEmpty(card.Badge)) NeiSkin.SlotLabels(icon, null, null, card.Alert, card.Badge);
                var hit = RecipeListLayout.VisibleHit(rect, visible, visible.position);
                if (e.type == EventType.Repaint)
                    RegisterPlanItemTarget(hit, item?.BrowseId, PropertyQuery(amount.Ingredient), bookmark, amount.IsRequirement ? null : amount.ItemId);
                if (!hit.Contains(e.mousePosition + visible.position)) continue;
                if (bookmark) NeiSkin.Slot(rect, hovered: true);
                else if (e.type == EventType.Repaint) NeiSkin.BookmarkTint(rect, new Color32(255, 255, 255, 52));
                if (e.type == EventType.Repaint) HoverPlanMaterial(hit, card, item, state.Model.Materials[index], bookmark);
                if (bookmark && concrete && e.type == EventType.MouseDown && e.button is 0 or 1 && !(PlayerCamera.main && PlayerCamera.main.dragItem))
                { lookup = amount.ItemId; usage = e.button == 1; e.Use(); }
            }
        }
        finally { GUI.EndGroup(); }
        if (lookup != null) Lookup(lookup, usage);
    }

    private static Rect DrawBookmarkMaterialCard(Rect rect, float slot, PlanCard card)
    {
        NeiSkin.RecipeBar(rect);
        if (card.Alert is BookmarkSlotAlert.Missing or BookmarkSlotAlert.BlockedUpstream)
            NeiSkin.BookmarkTint(rect, card.Alert == BookmarkSlotAlert.Missing ? BookmarkShortageTint : BookmarkUpstreamTint);
        var icon = new Rect(rect.xMax - slot - 3, rect.center.y - slot / 2, slot, slot);
        float textWidth = icon.x - rect.x - 6;
        if (card.Condition is { } condition)
        {
            (icon, var caption) = SlotConditionLayout.PlanMaterial(rect, slot);
            textWidth = Mathf.Min(caption.x, icon.x) - rect.x - 6;
            NeiSkin.PlanCondition(caption, condition, TextAnchor.LowerCenter);
        }
        float y = rect.center.y - (card.Lines.Length + 1) * 7.5f;
        NeiSkin.Label(new Rect(rect.x + 4, y, textWidth, 16), card.Title);
        for (int line = 0; line < card.Lines.Length; line++)
            NeiSkin.Label(new Rect(rect.x + 4, y + (line + 1) * 15, textWidth, 16), card.Lines[line],
                color: line == 0 && card.Alert == BookmarkSlotAlert.Missing ? ShortageAccentInk :
                    line == 0 && card.Alert == BookmarkSlotAlert.BlockedUpstream ? UpstreamAccentInk : null);
        return icon;
    }

    private void HoverPlanMaterial(Rect hit, PlanCard card, CatalogItem? item, PlanPreviewModel.Material row, bool bookmark)
    {
        var tip = PlanTooltip.Customize(card.Title, PlanDetails(card), bookmark ? null : _orderProduct,
            bookmark ? 0 : _orderQuantity, card.Amount.ItemId, row.RecipeId, "material", row.Stored + row.Craft + row.Missing,
            row.Stored, row.Craft, row.Missing, row.Startup, card.Amount.IsLiquid, batches: row.Batches,
            isCatalyst: card.Amount.IsCatalyst, isRequirement: card.Amount.IsRequirement);
        PlanHover(hit, tip.Title, tip.Details, item, card.Amount.Ingredient, null);
    }

    private string PlanDetails(PlanCard card) => card.Condition == null ? card.Note :
        SlotDecoration.Append(card.Note, L("recipe.condition", card.Condition))!;

    private void HoverPlanNode(Rect hit, PlanPreviewState state, int index, bool bookmark)
    {
        var card = state.Nodes[index];
        var nodes = state.Model.Nodes;
        var node = nodes[index];
        var request = node.Role == PlanPreviewModel.Kind.Request ? node : nodes[node.Parent];
        var step = node.Step >= 0 ? node.Step : request.Parent >= 0 ? nodes[request.Parent].Step : -1;
        var related = step >= 0 ? state.Model.Status.ForEntry(step)?.Step : null;
        string? recipe = related?.Recipe.Id ?? (bookmark ? null : OrderResultRecipeId(card.Amount.ItemId));
        string role = node.Role switch
        {
            PlanPreviewModel.Kind.Craft => "craft",
            PlanPreviewModel.Kind.Stored => "stored",
            PlanPreviewModel.Kind.Missing => "missing",
            _ => "request"
        };
        var details = PlanDetails(card);
        if (node == request && node.HasChildren)
            details += "\n" + L(state.Canvas.Folded.Contains(index) ? "plan.view.expand" : "plan.view.collapse");
        var tip = PlanTooltip.Customize(card.Title, details, bookmark ? null : _orderProduct, bookmark ? 0 : _orderQuantity,
            card.Amount.ItemId, recipe, role, node.Quantity, request.Stored, request.Craft, request.Missing, 0, card.Amount.IsLiquid,
            entryIndex: step, batches: related?.Batches ?? 0, isCatalyst: card.Amount.IsCatalyst, isRequirement: card.Amount.IsRequirement);
        _catalog.TryGetItem(card.Amount.ItemId, out var item);
        PlanHover(hit, tip.Title, tip.Details, node == request ? item : null, node == request ? card.Amount.Ingredient : null, null);
    }

    private static void DrawPlanScrollbar(Rect viewport, TerminalScrollGeometry bar, float step, PlanPreviewState state)
    {
        var e = Event.current;
        float scroll = bar.Clamp(state.Scroll.y);
        if (bar.Enabled && GUI.enabled && GUIUtility.hotControl == 0 &&
            e.type == EventType.ScrollWheel && viewport.Contains(e.mousePosition) && e.delta.y != 0)
        {
            scroll = bar.Wheel(scroll, e.delta.y, step);
            e.Use();
        }
        state.Scroll = new Vector2(0, DrawTerminalScrollbar(bar, scroll, ref state.DragThumb, ref state.GrabOffset));
    }

    private static float DrawTerminalScrollbar(TerminalScrollGeometry bar, float scroll, ref bool dragging, ref float grabOffset)
    {
        var e = Event.current;
        scroll = bar.Clamp(scroll);
        if (!bar.Enabled || !GUI.enabled || GUIUtility.hotControl != 0 ||
            e.type == EventType.Repaint && !Input.GetMouseButton(0)) dragging = false;
        else if (e.button == 0)
        {
            if (e.type == EventType.MouseDown && bar.Hit.Contains(e.mousePosition))
            {
                var thumb = bar.Thumb(scroll);
                dragging = true;
                grabOffset = thumb.Contains(e.mousePosition) ? e.mousePosition.y - thumb.y : thumb.height / 2;
            }
            if (dragging && e.type is EventType.MouseDown or EventType.MouseDrag or EventType.MouseUp)
            {
                scroll = bar.ScrollAt(e.mousePosition.y - grabOffset);
                if (e.type == EventType.MouseUp) dragging = false;
                e.Use();
            }
        }
        if (e.type != EventType.Repaint) return scroll;
        var track = bar.Track;
        float top = 3 * bar.Scale, bottom = bar.Scale;
        NeiSkin.OrderTerminalFrame(new Rect(track.x, track.y, track.width, top), "order_scroll_groove_top");
        NeiSkin.OrderTerminalFrame(new Rect(track.x, track.y + top, track.width, track.height - top - bottom), "order_scroll_groove_body");
        NeiSkin.OrderTerminalFrame(new Rect(track.x, track.yMax - bottom, track.width, bottom), "order_scroll_groove_bottom");
        NeiSkin.OrderTerminalFrame(bar.Thumb(scroll), bar.Enabled ? "order_scroll_thumb" : "order_scroll_thumb_disabled");
        return scroll;
    }
}
