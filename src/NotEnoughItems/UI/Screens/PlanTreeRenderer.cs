using System;
using System.Globalization;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private static readonly Color32 TreeMissing = new(227, 68, 68, 255), TreeBlocked = new(255, 213, 74, 255),
        TreeLine = new(221, 221, 221, 255),
        TreeMatch = new(255, 255, 85, 255), TreeCurrentMatch = new(255, 170, 0, 255);

    // The host owns the text field/focus. Return the remainder of this single compact toolbar for it.
    private Rect DrawTreeTools(Rect bar, PlanPreviewState state)
    {
        float button = Mathf.Min(bar.height, bar.width / 7f);
        float foldWidth = Mathf.Min(97, bar.width * .31f);
        var fold = new Rect(bar.x, bar.y, foldWidth, bar.height);
        bool hiding = state.Canvas.HidingAvailable;
        if (NeiSkin.Button(fold, L(hiding ? "plan.tree.show_all" : "plan.tree.hide_available"), state.Nodes.Length > 0,
            selected: hiding, tooltip: L("plan.tree.controls")))
            state.Canvas.ToggleAvailable(state.Model.Nodes);
        bool hasMatches = state.Matches.Length != 0;
        if (NeiSkin.IconButton(new Rect(bar.xMax - 2 * button - 2, bar.y, button, bar.height), "previous", L("plan.tree.previous_match"), hasMatches))
            SelectTreeMatch(state, -1);
        if (NeiSkin.IconButton(new Rect(bar.xMax - button, bar.y, button, bar.height), "next", L("plan.tree.next_match"), hasMatches))
            SelectTreeMatch(state, +1);
        return Rect.MinMaxRect(fold.xMax + 3, bar.y, bar.xMax - 2 * button - 5, bar.yMax);
    }

    private static void SelectTreeMatch(PlanPreviewState state, int direction)
    {
        if (state.Matches.Length == 0) return;
        state.MatchIndex = Wrap(state.MatchIndex + direction, state.Matches.Length);
        state.Canvas.GoTo(state.Matches[state.MatchIndex], state.Model.Nodes);
    }

    // The pack already supplies shaded faces. Only alerts and search results need a tint.
    private static Color TreeFrameTint(PlanPreviewModel.Node node, bool match, bool focus)
    {
        if (focus) return TreeCurrentMatch;
        if (match) return TreeMatch;
        if (node.Alert == BookmarkSlotAlert.Missing) return TreeMissing;
        if (node.HasMissing) return TreeBlocked;
        return Color.white;
    }

    private void DrawCompactTree(Rect bounds, PlanPreviewState state, bool bookmark)
    {
        var canvas = state.Canvas;
        var nodes = state.Model.Nodes;
        var e = Event.current;
        // The recessed rim is stationary. All projections, clips and targets use its inner face.
        Rect viewport = Rect.MinMaxRect(bounds.x + 1, bounds.y + 1, bounds.xMax - 1, bounds.yMax - 1);
        Vector2 local = e.mousePosition - viewport.position;
        bool inside = viewport.Contains(e.mousePosition);
        canvas.Clamp(viewport.size);
        int hit = inside && e.type is EventType.MouseDown or EventType.Repaint ? canvas.Hit(local) : -1;
        if (e.type == EventType.ScrollWheel && inside && GUI.enabled)
        {
            // Unity commonly reports +/-3 for a wheel notch. The AE2 handler takes signed notches.
            float delta = e.delta.y != 0 ? e.delta.y : e.delta.x;
            if (delta != 0) canvas.Wheel(local, viewport.size, -Math.Sign(delta), e.shift, e.control);
            e.Use();
        }
        else if (e.type == EventType.MouseDown && e.button == 0 && inside && GUI.enabled && GUIUtility.hotControl == 0 && !(PlayerCamera.main && PlayerCamera.main.dragItem))
        {
            canvas.Press(local, hit);
            e.Use();
        }
        else if (canvas.Pressed && e.type == EventType.MouseDrag && e.button == 0)
        {
            canvas.Move(local, viewport.size);
            e.Use();
        }
        else if (canvas.Pressed && e.type == EventType.MouseUp && e.button == 0)
        {
            int click = canvas.Release(local, viewport.size);
            e.Use();
            if (click >= 0)
            {
                var node = nodes[click];
                if (node.Role == PlanPreviewModel.Kind.Request && node.HasChildren)
                {
                    if (!canvas.Folded.Add(click)) canvas.Folded.Remove(click);
                    canvas.Layout(nodes);
                }
                else if (bookmark && node.Step >= 0) VisitTreeStep(node.Step);
            }
        }
        else if (bookmark && GUI.enabled && GUIUtility.hotControl == 0 && e.type == EventType.MouseDown && e.button == 1 && hit >= 0 &&
            nodes[hit].Role == PlanPreviewModel.Kind.Request && _catalog.TryGetItem(nodes[hit].Amount.ItemId, out _) && !(PlayerCamera.main && PlayerCamera.main.dragItem))
        {
            e.Use();
            Lookup(nodes[hit].Amount.ItemId, usage: true);
        }
        if (e.type != EventType.Repaint) return;
        if (canvas.Pressed && !Input.GetMouseButton(0)) canvas.CancelPress();
        var clip = new Rect(Vector2.zero, viewport.size);
        float z = canvas.Zoom;
        bool dark = _plugin.TexturePack.Dark;
        NeiSkin.BookmarkTint(bounds, dark ? new Color32(114, 115, 128, 255) : new Color32(255, 255, 255, 255));
        NeiSkin.BookmarkTint(new Rect(bounds.x, bounds.y, bounds.width - 1, bounds.height - 1),
            dark ? new Color32(28, 29, 34, 255) : new Color32(85, 88, 110, 255));
        NeiSkin.BookmarkTint(viewport, dark ? new Color32(51, 52, 59, 255) : new Color32(155, 160, 181, 255));
        Rect hover = default;
        GUI.BeginGroup(viewport);
        try
        {
            // Never let a wire disappear between physical pixels when zoomed out.
            float pixel = 1f / Mathf.Max(.01f, GUI.matrix.m00);
            for (int layer = 0; layer < canvas.Paths.Length; layer++)
            {
                Color32 ink = layer == 2 ? TreeMissing : layer == 1 ? TreeBlocked : TreeLine;
                foreach (int i in canvas.Paths[layer])
                {
                    var wire = canvas.Wire(nodes[i].Parent, i, clip.size, pixel);
                    if (wire.Trunk.width > 0) NeiSkin.BookmarkTint(wire.Trunk, ink);
                    if (wire.Branch.width > 0) NeiSkin.BookmarkTint(wire.Branch, ink);
                    if (wire.Stem.width > 0) NeiSkin.BookmarkTint(wire.Stem, ink);
                }
            }
            int focus = state.MatchIndex >= 0 ? state.Matches[state.MatchIndex] : -1;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!canvas.Visible[i]) continue;
                Rect frame = canvas.NodeRect(i), fold = canvas.FoldRect(i);
                if (!clip.Overlaps(frame) && !clip.Overlaps(fold)) continue;
                if (hit == i)
                    hover = RecipeListLayout.VisibleHit(frame.Contains(local) ? frame : fold, viewport, viewport.position);
                var n = nodes[i];
                bool request = n.Role == PlanPreviewModel.Kind.Request;
                NeiSkin.TreeFrame(frame, request ? "plan_tree_request" : "plan_tree_task", TreeFrameTint(n, state.Highlight[i], i == focus));
                Vector2 at = canvas.ToLocal(canvas.Positions[i]);
                var icon = new Rect(at.x, at.y, PlanTreeCanvas.Icon * z, PlanTreeCanvas.Icon * z);
                var card = state.Nodes[i];
                if (request)
                {
                    _catalog.TryGetItem(n.Amount.ItemId, out var item);
                    DrawItemSprite(icon, n.Amount.ItemId, item, bookmark ? card.Title : "?", n.Amount.Ingredient, liquid: n.Amount.IsLiquid);
                    // Use the request frame's inner width; the icon alone is only 16px at 1x.
                    var top = SlotConditionLayout.PlanTree(frame, icon, z);
                    if (!string.IsNullOrEmpty(card.Badge))
                        NeiSkin.ScaledSlotValue(top, card.Badge!, 6 * z, TextAnchor.UpperLeft);
                    if (fold.width > 0) NeiSkin.TreeFrame(fold, "plan_tree_folded", Color.white);
                    var itemHit = RecipeListLayout.VisibleHit(frame, viewport, viewport.position);
                    RegisterPlanItemTarget(itemHit, item?.BrowseId, PropertyQuery(n.Amount.Ingredient), bookmark,
                        n.Amount.IsRequirement ? null : n.Amount.ItemId);
                }
                else
                {
                    string symbol = n.Role == PlanPreviewModel.Kind.Craft ? "plan_tree_craft" : n.Role == PlanPreviewModel.Kind.Stored ? "plan_tree_stock" : "plan_tree_missing";
                    NeiSkin.TreeFrame(icon, symbol, Color.white);
                }
                NeiSkin.ScaledSlotValue(SlotConditionLayout.PlanTreeCount(frame, icon, z), state.Counts[i],
                    6 * z, TextAnchor.LowerRight);
            }
            var markers = canvas.Indicators(clip.size);
            NeiSkin.BookmarkTint(markers.Horizontal, TreeLine);
            NeiSkin.BookmarkTint(markers.Vertical, TreeLine);
        }
        finally { GUI.EndGroup(); }
        if (hover.width > 0) HoverPlanNode(hover, state, hit, bookmark);
    }

    // GuiCraftingTree uses a four-character SI form.
    private static string TreeCount(double value)
    {
        string full = value.ToString("0.##", CultureInfo.InvariantCulture);
        if (full.Length <= 4 || value < 1000) return full;
        const string suffixes = "kMGTPE";
        for (int i = 0; i < suffixes.Length; i++)
        {
            value /= 1000;
            if (value >= 1000 && i + 1 < suffixes.Length) continue;
            string precise = (Math.Floor(value * 10) / 10).ToString("0.#", CultureInfo.InvariantCulture);
            return (precise.Length <= 3 ? precise : Math.Floor(value).ToString(CultureInfo.InvariantCulture)) + suffixes[i];
        }
        return full;
    }

}
