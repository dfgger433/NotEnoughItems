using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private sealed class PlanCard(BookmarkChainBalanceAmount amount, string title, string note,
        string[] lines, BookmarkSlotAlert alert, int step = -1, string search = "")
    {
        internal readonly BookmarkChainBalanceAmount Amount = amount;
        internal readonly string Title = title, Note = note, Search = title + "\n" + amount.ItemId + "\n" + note + "\n" + search;
        internal readonly string[] Lines = lines;
        internal readonly BookmarkSlotAlert Alert = alert;
        internal readonly int Step = step;
    }

    // One instance per owning screen. The order review never resolves entry indices against saved bookmarks.
    private sealed class PlanPreviewState
    {
        internal bool Tree, Panning, Chinese;
        internal int Issue;
        internal Vector2 Scroll;
        internal BookmarkChainBalanceResult? Plan;
        internal PlanPreviewModel Model = null!;
        internal PlanCard[] Materials = Array.Empty<PlanCard>(), Nodes = Array.Empty<PlanCard>();
        internal int[] VisibleMaterials = Array.Empty<int>();
        internal readonly HashSet<int> Collapsed = new();
        internal bool[] VisibleNodes = Array.Empty<bool>();
        internal Vector2[] Positions = Array.Empty<Vector2>();
        internal Vector2 Extent;
        internal string? Query;
        internal bool CenterTree;

        internal void Reset()
        {
            Plan = null;
            Tree = Panning = false;
            Scroll = Vector2.zero;
            Collapsed.Clear();
        }

        internal void Select(bool tree)
        {
            if (Tree == tree) return;
            Tree = tree;
            Panning = false;
            Scroll = Vector2.zero;
            CenterTree = tree;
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

    // Drawn inside the order confirmation page, below its requested item and above its actions.
    private void DrawPlanPreview(Rect bounds, PlanPreviewState state, BookmarkChainBalanceResult plan)
    {
        DrawPlanModes(new Rect(bounds.x, bounds.y, bounds.width, 22), state, active: true);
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
        DrawPlanBody(bounds, state, "", bookmark: false);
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
            string[] lines = PlanAmounts(a, row.Stored, row.Craft, row.Missing);
            string note = string.Join("\n", lines);
            if (a.IsCatalyst) note = L("bookmark.retained_tool") + "\n" + note;
            return new PlanCard(a, TreeName(a), note, lines,
                row.Missing > 0 ? BookmarkSlotAlert.Missing : BookmarkSlotAlert.None);
        }).ToArray();
        state.Nodes = state.Model.Nodes.Select(node =>
        {
            var a = node.Amount;
            if (state.Model.Status.ForEntry(node.Step) is { } step)
            {
                var row = PreviewStepRow(state.Model.Status, step);
                return new PlanCard(a, row.Title, row.Note + "\n" + TreeName(a) + "  ×" + TreeQty(a, node.Quantity),
                    Array.Empty<string>(), node.Alert, node.Step, row.Search);
            }
            string[] lines = node.Goal
                ? PlanAmounts(a, a.AvailableQuantity, a.PlannedSupply, node.Alert == BookmarkSlotAlert.Missing ? a.Quantity - a.AvailableQuantity - a.PlannedSupply : 0)
                : PlanAmounts(a, Math.Max(0, a.AvailableQuantity - a.PlannedSupply), 0, BookmarkChainStatus.ShortageOf(a));
            string quantity = (node.Goal ? L("chain.tree.product") + "  ·  " : "") + L("chain.tip.quantity", TreeQty(a, node.Quantity));
            return new PlanCard(a, TreeName(a), string.Join("\n", new[] { quantity }.Concat(lines)), lines, node.Alert);
        }).ToArray();
        if (newPlan) { state.Issue = 0; state.Collapsed.Clear(); }
        state.Query = null;
    }

    private string[] PlanAmounts(BookmarkChainBalanceAmount amount, double stored, double craft, double missing)
    {
        var lines = new List<string>(3);
        if (missing > 1e-7) lines.Add(L("plan.view.missing", TreeQty(amount, missing)));
        if (stored > 1e-7) lines.Add(L("plan.view.stored", TreeQty(amount, stored)));
        if (craft > 1e-7) lines.Add(L("plan.view.craft", TreeQty(amount, craft)));
        return lines.ToArray();
    }

    private static void FilterPlan(PlanPreviewState state, string query)
    {
        if (state.Query == query) return;
        bool changed = state.Query != null;
        state.Query = query;
        bool Matches(PlanCard card) => card.Search.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        state.VisibleMaterials = Enumerable.Range(0, state.Materials.Length).Where(i => Matches(state.Materials[i])).ToArray();
        var nodes = state.Model.Nodes;
        var visible = state.VisibleNodes = state.Nodes.Select(Matches).ToArray();
        // A tree search retains the paths to matches and temporarily opens collapsed ancestors.
        if (query.Length != 0)
        {
            for (int i = nodes.Count - 1; i >= 0; i--)
                if (visible[i] && nodes[i].Parent >= 0) visible[nodes[i].Parent] = true;
        }
        else
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].Parent is int p && p >= 0) visible[i] = visible[p] && !state.Collapsed.Contains(p);
        }
        // Size the subtrees in leaf columns, then place parents above the centre of their children.
        var widths = new int[nodes.Count];
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            if (!visible[i]) continue;
            widths[i] = Math.Max(1, widths[i]);
            if (nodes[i].Parent >= 0) widths[nodes[i].Parent] += widths[i];
        }
        var next = new int[nodes.Count];
        state.Positions = new Vector2[nodes.Count];
        int roots = 0, levels = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (!visible[i]) continue;
            int p = nodes[i].Parent, left = p < 0 ? roots : next[p];
            if (p < 0) roots += widths[i]; else next[p] += widths[i];
            next[i] = left;
            state.Positions[i] = new Vector2(left + widths[i] * .5f, nodes[i].Depth);
            levels = Math.Max(levels, nodes[i].Depth + 1);
        }
        state.Extent = new Vector2(roots, levels);
        if (changed) { state.Scroll = Vector2.zero; state.CenterTree = true; }
    }

    private void DrawPlanBody(Rect viewport, PlanPreviewState state, string query, bool bookmark)
    {
        if (viewport.height <= 4 || viewport.width <= 22) return;
        FilterPlan(state, query.Trim());
        bool tree = state.Tree;
        if (tree ? state.Extent.x == 0 : state.VisibleMaterials.Length == 0)
        {
            NeiSkin.Text(viewport, L(query.Trim().Length > 0 ? "chain.tree.no_match" : bookmark ? "chain.tree.no_steps" : "plan.view.empty"));
            return;
        }
        float width = viewport.width - 18, slot = Mathf.Clamp(29 * IconScale, 23, 44);
        int cols = Math.Max(1, Math.Min(3, (int)(width / (107 + slot))));
        float cellWidth = width / cols, pitch = Math.Max(66, slot + 9);
        float dx = slot + 46, dy = slot + 50;
        float gridWidth = state.Extent.x * dx;
        var content = tree ? new Rect(0, 0, Mathf.Max(width, gridWidth), state.Extent.y * dy + 8) :
            new Rect(0, 0, width, ((state.VisibleMaterials.Length + cols - 1) / cols) * pitch);
        bool wide = tree && content.width > width;
        var visible = new Rect(viewport.x, viewport.y, width, Math.Max(0, viewport.height - (wide ? 18 : 0)));
        float origin = Math.Max(0, (content.width - gridWidth) / 2);
        Vector2 At(int i) => new(origin + state.Positions[i].x * dx, 7 + state.Positions[i].y * dy);
        if (tree && state.CenterTree)
        {
            int firstRoot = Array.FindIndex(state.VisibleNodes, shown => shown);
            state.Scroll.x = At(firstRoot).x - width / 2;
            state.CenterTree = false;
        }
        var e = Event.current;
        PanPreview(visible, state);
        state.Scroll.x = Mathf.Clamp(state.Scroll.x, 0, Math.Max(0, content.width - width));
        state.Scroll.y = Mathf.Clamp(state.Scroll.y, 0, Math.Max(0, content.height - visible.height));
        state.Scroll = NeiSkin.BeginScrollView(viewport, state.Scroll, content, wide, vertical: true, recipe: true);
        Vector2 offset = viewport.position - state.Scroll;
        var localVisible = new Rect(state.Scroll, visible.size);
        int jump = -1, toggle = -1;
        string? lookup = null;
        bool usage = false;
        try
        {
            if (tree)
            {
                var nodes = state.Model.Nodes;
                if (e.type == EventType.Repaint)
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        if (!state.VisibleNodes[i] || nodes[i].Parent < 0) continue;
                        var child = At(i);
                        var parent = At(nodes[i].Parent);
                        parent.y += slot + 16;
                        var bounds = Rect.MinMaxRect(Math.Min(child.x, parent.x) - 1, parent.y, Math.Max(child.x, parent.x) + 1, child.y);
                        if (localVisible.Overlaps(bounds)) DrawPlanWire(parent, child, nodes[i].Alert);
                    }
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (!state.VisibleNodes[i]) continue;
                    var pos = At(i);
                    var icon = new Rect(pos.x - slot / 2, pos.y, slot, slot);
                    var rect = new Rect(pos.x - dx / 2 + 2, pos.y, dx - 4, slot + 16);
                    if (!rect.Overlaps(localVisible)) continue;
                    var card = state.Nodes[i];
                    DrawPlanIcon(icon, card, nodes[i].Quantity);
                    var caption = new Rect(rect.x, icon.yMax, rect.width, 16);
                    string title = card.Step >= 0 && state.Model.Status.ForEntry(card.Step) is { } step ? $"#{step.Number} ×{step.Step.Batches}" : card.Title;
                    NeiSkin.Label(caption, title, TextAnchor.MiddleCenter);
                    if (nodes[i].HasChildren && state.Query?.Length == 0)
                    {
                        bool folded = state.Collapsed.Contains(i);
                        var button = new Rect(icon.xMax + 1, icon.y + 1, 16, 16);
                        if (NeiSkin.IconButton(button, folded ? "add" : "remove", L(folded ? "plan.view.expand" : "plan.view.collapse"),
                            maxIconSize: 8, inputClip: localVisible)) toggle = i;
                        if (button.Contains(e.mousePosition)) continue;
                    }
                    Interact(card, rect, icon);
                }
            }
            else
            {
                int start = Math.Max(0, (int)(state.Scroll.y / pitch) * cols);
                int end = Math.Min(state.VisibleMaterials.Length, Mathf.CeilToInt((state.Scroll.y + visible.height) / pitch) * cols);
                for (int i = start; i < end; i++)
                {
                    var card = state.Materials[state.VisibleMaterials[i]];
                    var rect = new Rect((i % cols) * cellWidth, (i / cols) * pitch, cellWidth - 2, pitch - 2);
                    NeiSkin.RecipeBar(rect);
                    if (card.Alert == BookmarkSlotAlert.Missing) NeiSkin.BookmarkTint(rect, BookmarkShortageTint);
                    var icon = new Rect(rect.xMax - slot - 3, rect.center.y - slot / 2, slot, slot);
                    DrawPlanIcon(icon, card, null);
                    float textWidth = icon.x - rect.x - 6, y = rect.center.y - (card.Lines.Length + 1) * 7.5f;
                    NeiSkin.Label(new Rect(rect.x + 4, y, textWidth, 16), card.Title);
                    for (int line = 0; line < card.Lines.Length; line++)
                        NeiSkin.Label(new Rect(rect.x + 4, y + (line + 1) * 15, textWidth, 16), card.Lines[line],
                            color: line == 0 && card.Alert == BookmarkSlotAlert.Missing ? ShortageAccentInk : null);
                    Interact(card, rect, icon);
                }
            }
        }
        finally { GUI.EndScrollView(); }
        if (toggle >= 0)
        {
            if (!state.Collapsed.Add(toggle)) state.Collapsed.Remove(toggle);
            state.Query = null;
        }
        if (jump >= 0) VisitTreeStep(jump);
        else if (lookup != null) Lookup(lookup, usage);

        void Interact(PlanCard card, Rect rect, Rect icon)
        {
            var hit = RecipeListLayout.VisibleHit(rect, visible, offset);
            var iconHit = RecipeListLayout.VisibleHit(icon, visible, offset);
            bool stepLink = bookmark && card.Step >= 0;
            var itemHit = stepLink ? iconHit : hit;
            bool concrete = _catalog.TryGetItem(card.Amount.ItemId, out var item);
            var property = PropertyQuery(card.Amount.Ingredient);
            if (bookmark && e.type == EventType.Repaint && itemHit.width > 0 && (concrete || property != null))
                _itemTargets.Add((itemHit, item?.BrowseId, property));
            if (!hit.Contains(e.mousePosition + offset)) return;
            NeiSkin.Slot(rect, hovered: true);
            bool onItem = itemHit.Contains(e.mousePosition + offset);
            if (e.type == EventType.Repaint)
            {
                if (onItem) ItemHover(itemHit, TreeName(card.Amount), item, card.Title == TreeName(card.Amount) ? card.Note : card.Title + "\n" + card.Note,
                    ingredient: card.Amount.Ingredient);
                else Tip(card.Title, card.Note);
            }
            if (e.type != EventType.MouseDown || e.button is not (0 or 1) || PlayerCamera.main && PlayerCamera.main.dragItem) return;
            if (bookmark && onItem && concrete) { lookup = card.Amount.ItemId; usage = e.button == 1; }
            else if (stepLink && e.button == 0) jump = card.Step;
            else return;
            e.Use();
        }
    }

    private void DrawPlanIcon(Rect rect, PlanCard card, double? quantity)
    {
        var amount = card.Amount;
        NeiSkin.RecipeSlot(rect);
        if (ChainSlotTint(card.Alert) is { } tint) NeiSkin.BookmarkTint(rect, tint);
        NeiSkin.SlotAlert(rect, card.Alert);
        _catalog.TryGetItem(amount.ItemId, out var item);
        DrawItemSprite(new Rect(rect.x + 3, rect.y + 3, rect.width - 6, rect.height - 6), amount.ItemId, item, TreeName(amount), amount.Ingredient, liquid: amount.IsLiquid);
        if (quantity is double count) NeiSkin.SlotAmount(rect, new SlotQuantity(count, amount.IsLiquid));
    }

    private static void DrawPlanWire(Vector2 parent, Vector2 child, BookmarkSlotAlert alert)
    {
        float elbow = Mathf.Floor((parent.y + child.y) / 2);
        Color ink = alert switch
        {
            BookmarkSlotAlert.Missing => ShortageAccentInk,
            BookmarkSlotAlert.BlockedUpstream => UpstreamAccentInk,
            _ => new Color32(104, 108, 125, 255)
        };
        NeiSkin.BookmarkTint(new Rect(parent.x, parent.y, 1, elbow - parent.y), ink);
        NeiSkin.BookmarkTint(new Rect(Math.Min(parent.x, child.x), elbow, Math.Abs(child.x - parent.x) + 1, 1), ink);
        NeiSkin.BookmarkTint(new Rect(child.x, elbow, 1, child.y - elbow), ink);
    }

    private static void PanPreview(Rect bounds, PlanPreviewState state)
    {
        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 2 && bounds.Contains(e.mousePosition))
        { state.Panning = true; e.Use(); }
        if (!state.Panning) return;
        if (e.type == EventType.MouseDrag && e.button == 2) { state.Scroll -= e.delta; e.Use(); }
        else if (e.type == EventType.MouseUp && e.button == 2) { state.Panning = false; e.Use(); }
        else if (e.type == EventType.Repaint && !Input.GetMouseButton(2)) state.Panning = false;
    }
}
