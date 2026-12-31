using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private sealed class PlanCard(BookmarkChainBalanceAmount amount, string title, string note,
        string[] lines, BookmarkSlotAlert alert, string search = "", string? condition = null, SlotDecoration decoration = default)
    {
        internal readonly BookmarkChainBalanceAmount Amount = amount;
        internal readonly string Title = title, Note = SlotDecoration.Append(note, decoration.Details)!, Search = title + "\n" + amount.ItemId + "\n" + search;
        internal readonly string? Badge = decoration.Badge;
        internal readonly string[] Lines = lines;
        internal readonly string? Condition = condition;
        internal readonly BookmarkSlotAlert Alert = alert;
    }

    // One instance per owning screen. The order review never resolves entry indices against saved bookmarks.
    private sealed class PlanPreviewState
    {
        internal bool Tree, Panning, DragThumb, Chinese;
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

    private void DrawPlanPreview(Rect bounds, PlanPreviewState state, BookmarkChainBalanceResult plan)
    {
        bool wasTree = state.Tree;
        DrawPlanModes(new Rect(bounds.x, bounds.y, bounds.width, 22), state, active: true);
        if (state.Tree != wasTree && NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("order.view", () => $"phase=switch target={NeiDiagnostics.Value(_orderProduct)} quantity={_orderQuantity} view={(state.Tree ? "tree" : "list")}");
        bounds.yMin += 26;
        PreparePlanPreview(state, plan);
        if (plan.Diagnostics.Count > 0 && bounds.height >= 51)
        {
            var bar = new Rect(bounds.x, bounds.y, bounds.width, 21);
            state.Issue = Math.Clamp(state.Issue, 0, plan.Diagnostics.Count - 1);
            if (plan.Diagnostics.Count > 1)
            {
                if (NeiSkin.IconButton(new Rect(bar.xMax - 43, bar.y, 20, 20), "previous", L("chain.tree.plan_notes")))
                    state.Issue = Wrap(state.Issue - 1, plan.Diagnostics.Count);
                if (NeiSkin.IconButton(new Rect(bar.xMax - 21, bar.y, 20, 20), "next", L("chain.tree.plan_notes")))
                    state.Issue = Wrap(state.Issue + 1, plan.Diagnostics.Count);
                bar.width -= 46;
            }
            var issue = plan.Diagnostics[state.Issue];
            string message = issue.DisplayMessage(_plugin.Chinese);
            NeiSkin.Label(bar, message, color: UpstreamAccentInk);
            if (bar.Contains(Event.current.mousePosition)) Tip(message, issue.ItemId + "  " + issue.RecipeId);
            bounds.yMin += 24;
        }
        if (state.Tree && bounds.height >= 48)
        {
            Rect field = DrawTreeTools(new Rect(bounds.x, bounds.y, bounds.width, 20), state);
            _orderTextRect = field;
            state.Search = DrawSearchInput(field, state.Search, L("chain.tree.search_hint"), OrderSearchControl);
            bounds.yMin += 23;
        }
        DrawPlanBody(bounds, state, state.Tree ? state.Search : "", bookmark: false);
    }

    private void PreparePlanPreview(PlanPreviewState state, BookmarkChainBalanceResult plan, BookmarkChainStatus? status = null)
    {
        if (ReferenceEquals(state.Plan, plan) && state.Chinese == _plugin.Chinese) return;
        bool newPlan = !ReferenceEquals(state.Plan, plan);
        state.Plan = plan;
        state.Chinese = _plugin.Chinese;
        state.Model = new PlanPreviewModel(plan, status);
        state.Materials = state.Model.Materials.Select(row =>
        {
            var a = row.Amount;
            string[] lines = PlanAmounts(a, row.Stored, row.Craft, row.Missing, row.Startup);
            string note = string.Join("\n", lines);
            if (row.Startup > 1e-7) note += "\n" + L("plan.view.startup_hint");
            if (a.IsCatalyst) note = L("bookmark.retained_tool") + "\n" + note;
            var alert = row.Missing > 1e-7 ? BookmarkSlotAlert.Missing :
                row.Startup > 1e-7 ? BookmarkSlotAlert.BlockedUpstream : BookmarkSlotAlert.None;
            return new PlanCard(a, TreeName(a), note, lines, alert, note, row.Condition ?? InputConditions.Caption(a.Ingredient), row.Decoration);
        }).ToArray();
        state.Nodes = state.Model.Nodes.Select(node =>
        {
            var a = node.Amount;
            var role = node.Role;
            string name = TreeName(a), units = TreeQty(a, node.Quantity);
            if (role == PlanPreviewModel.Kind.Craft && state.Model.Status.ForEntry(node.Step) is { } source)
            {
                var row = PreviewStepRow(state.Model.Status, source);
                return new PlanCard(a, row.Title, row.Note + "\n" + name + "  ×" + units,
                    Array.Empty<string>(), node.Alert, L("plan.view.craft", units), decoration: node.Decoration);
            }
            if (role != PlanPreviewModel.Kind.Request)
                return new PlanCard(a, L(role == PlanPreviewModel.Kind.Missing ? "plan.view.missing" : "plan.view.stored", units), name,
                    Array.Empty<string>(), node.Alert);
            string quantity = (node.Goal ? L("chain.tree.product") + "  ·  " : "") + L("chain.tip.quantity", units);
            var lines = PlanAmounts(a, node.Stored, node.Craft, node.Missing);
            string note = string.Join("\n", new[] { quantity }.Concat(lines));
            if (a.IsCatalyst) note = L("bookmark.retained_tool") + "\n" + note;
            return new PlanCard(a, name, note, lines, node.Alert, condition: node.Condition ?? InputConditions.Caption(a.Ingredient), decoration: node.Decoration);
        }).ToArray();
        state.Counts = state.Model.Nodes.Select(node => TreeCount(node.Role == PlanPreviewModel.Kind.Craft &&
            state.Model.Status.ForEntry(node.Step) is { } source ? source.Step.Batches : node.Quantity)).ToArray();
        if (newPlan) { state.Issue = 0; state.Canvas.Reset(); }
        state.Canvas.Layout(state.Model.Nodes);
        state.Query = null;
        state.Matches = Array.Empty<int>();
        state.MatchIndex = -1;
    }

    private string[] PlanAmounts(BookmarkChainBalanceAmount amount, double stored, double craft, double missing, double startup = 0)
    {
        var lines = new List<string>(4);
        if (missing > 1e-7) lines.Add(L("plan.view.missing", TreeQty(amount, missing)));
        if (startup > 1e-7) lines.Add(L("plan.view.startup", TreeQty(amount, startup)));
        if (stored > 1e-7) lines.Add(L("plan.view.stored", TreeQty(amount, stored)));
        if (craft > 1e-7) lines.Add(L("plan.view.craft", TreeQty(amount, craft)));
        return lines.ToArray();
    }

    private static void FilterPlan(PlanPreviewState state, string query)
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
            state.VisibleMaterials = Enumerable.Range(0, state.Materials.Length).Where(i => Matches(state.Materials[i])).ToArray();
        }
    }

    private void DrawPlanBody(Rect viewport, PlanPreviewState state, string query, bool bookmark)
    {
        if (viewport.height <= 4 || viewport.width <= 22) return;
        FilterPlan(state, query.Trim());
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
            int start = Math.Max(0, (int)(state.Scroll.y / layout.Pitch) * layout.Columns);
            int end = Math.Min(state.VisibleMaterials.Length, Mathf.CeilToInt((state.Scroll.y + visible.height) / layout.Pitch) * layout.Columns);
            for (int i = start; i < end; i++)
            {
                int index = state.VisibleMaterials[i];
                var card = state.Materials[index];
                var rect = layout.Cell(i, state.Scroll.y);
                var icon = bookmark ? DrawBookmarkMaterialCard(rect, layout.Slot, card) : rect;
                var amount = card.Amount;
                NeiSkin.RecipeSlot(icon);
                if (ChainSlotTint(card.Alert) is { } tint) NeiSkin.BookmarkTint(icon, tint);
                NeiSkin.SlotAlert(icon, card.Alert);
                bool concrete = _catalog.TryGetItem(amount.ItemId, out var item);
                DrawItemSprite(new Rect(icon.x + 3, icon.y + 3, icon.width - 6, icon.height - 6), amount.ItemId, item, bookmark ? card.Title : "?",
                    amount.Ingredient, liquid: amount.IsLiquid);
                if (!bookmark || !string.IsNullOrEmpty(card.Badge))
                    NeiSkin.SlotLabels(icon, null, bookmark ? null : state.Model.Materials[index].OrderQuantity, card.Alert, card.Badge);
                var hit = RecipeListLayout.VisibleHit(rect, visible, visible.position);
                if (e.type == EventType.Repaint)
                    RegisterPlanItemTarget(hit, item?.BrowseId, PropertyQuery(amount.Ingredient), bookmark, amount.IsRequirement ? null : amount.ItemId);
                if (!hit.Contains(e.mousePosition + visible.position)) continue;
                NeiSkin.Slot(rect, hovered: true);
                if (e.type == EventType.Repaint) HoverPlanItem(hit, card, item);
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

    private void HoverPlanItem(Rect hit, PlanCard card, CatalogItem? item)
    {
        var ingredient = card.Amount.Ingredient;
        string? summary = card.Condition != InputConditions.Caption(ingredient) ? card.Condition : null;
        ItemHover(hit, card.Title, item, card.Note, ingredient: ingredient, conditionSummary: summary, includeDecoration: false);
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
