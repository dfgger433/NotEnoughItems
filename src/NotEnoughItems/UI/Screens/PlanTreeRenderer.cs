using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private static readonly Color32 TreeMissing = new(227, 68, 68, 255), TreeBlocked = new(255, 213, 74, 255),
        TreeLine = new(221, 221, 221, 255), TreeRequest = new(170, 170, 170, 255), TreeTask = new(119, 119, 119, 255),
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

    private void DrawCompactTree(Rect viewport, PlanPreviewState state, bool bookmark)
    {
        var canvas = state.Canvas;
        var nodes = state.Model.Nodes;
        var e = Event.current;
        Vector2 local = e.mousePosition - viewport.position;
        bool inside = viewport.Contains(e.mousePosition);
        canvas.Clamp(viewport.size);
        int hit = inside ? canvas.Hit(local) : -1;
        if (e.type == EventType.ScrollWheel && inside)
        {
            // Unity commonly reports +/-3 for a wheel notch. The AE2 handler takes signed notches.
            float delta = e.delta.y != 0 ? e.delta.y : e.delta.x;
            if (delta != 0) canvas.Wheel(local, viewport.size, -Math.Sign(delta), e.shift, e.control);
            e.Use();
        }
        else if (e.type == EventType.MouseDown && e.button == 0 && inside && GUIUtility.hotControl == 0 && !(PlayerCamera.main && PlayerCamera.main.dragItem))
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
        else if (bookmark && e.type == EventType.MouseDown && e.button == 1 && hit >= 0 &&
            nodes[hit].Role == PlanPreviewModel.Kind.Request && _catalog.TryGetItem(nodes[hit].Amount.ItemId, out _) && !(PlayerCamera.main && PlayerCamera.main.dragItem))
        {
            e.Use();
            Lookup(nodes[hit].Amount.ItemId, usage: true);
        }
        if (e.type != EventType.Repaint) return;
        if (canvas.Pressed && !Input.GetMouseButton(0)) canvas.CancelPress();
        var clip = new Rect(Vector2.zero, viewport.size);
        float z = canvas.Zoom;
        GUI.BeginGroup(viewport);
        try
        {
            // Normal paths first. Shared sections of a wire must retain the most severe colour.
            for (int layer = 0; layer < 3; layer++)
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (!canvas.Visible[i] || n.Parent < 0 || (n.Alert == BookmarkSlotAlert.Missing ? 2 : n.HasMissing ? 1 : 0) != layer) continue;
                Vector2 parent = canvas.ToLocal(canvas.Positions[n.Parent] + new Vector2(8, 18));
                Vector2 child = canvas.ToLocal(canvas.Positions[i] + new Vector2(8, -3));
                if (child.y < 0 || parent.y > clip.height || child.x < 0 || parent.x > clip.width) continue;
                float elbow = Mathf.Floor((canvas.Positions[n.Parent].y + 18 + canvas.Positions[i].y - 3) / 2);
                float y = canvas.ToLocal(new Vector2(0, elbow)).y;
                Color32 ink = layer == 2 ? TreeMissing : layer == 1 ? TreeBlocked : TreeLine;
                NeiSkin.BookmarkTint(new Rect(parent.x, parent.y, z, y - parent.y + z), ink);
                NeiSkin.BookmarkTint(new Rect(parent.x, y, child.x - parent.x + z, z), ink);
                NeiSkin.BookmarkTint(new Rect(child.x, y, z, child.y - y + z), ink);
            }
            int focus = state.MatchIndex >= 0 ? state.Matches[state.MatchIndex] : -1;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!canvas.Visible[i]) continue;
                Rect frame = canvas.NodeRect(i);
                if (!clip.Overlaps(frame)) continue;
                var n = nodes[i];
                bool request = n.Role == PlanPreviewModel.Kind.Request;
                Color32 ink = i == focus ? TreeCurrentMatch : state.Highlight[i] ? TreeMatch : n.Alert == BookmarkSlotAlert.Missing ? TreeMissing :
                    n.HasMissing ? TreeBlocked : request ? TreeRequest : TreeTask;
                NeiSkin.TreeFrame(frame, request ? "plan_tree_request" : "plan_tree_task", ink);
                Vector2 at = canvas.ToLocal(canvas.Positions[i]);
                var icon = new Rect(at.x, at.y, PlanTreeCanvas.Icon * z, PlanTreeCanvas.Icon * z);
                var card = state.Nodes[i];
                if (request)
                {
                    _catalog.TryGetItem(n.Amount.ItemId, out var item);
                    DrawItemSprite(icon, n.Amount.ItemId, item, card.Title, n.Amount.Ingredient, liquid: n.Amount.IsLiquid);
                    // Use the request frame's inner width; the icon alone is only 16px at 1x.
                    if (card.Condition is { } condition)
                        NeiSkin.PlanCondition(SlotConditionLayout.PlanTree(frame, icon, z), condition, TextAnchor.UpperRight);
                    if (canvas.Folded.Contains(i)) NeiSkin.TreeFrame(new Rect(icon.x + 3*z, icon.y + 19*z, 4*z, 4*z), "plan_tree_folded", Color.white);
                    var itemHit = RecipeListLayout.VisibleHit(frame, viewport, viewport.position);
                    RegisterPlanItemTarget(itemHit, item?.BrowseId, PropertyQuery(n.Amount.Ingredient), bookmark,
                        n.Amount.IsRequirement ? null : n.Amount.ItemId);
                    if (hit == i) HoverPlanItem(itemHit, card, item);
                }
                else
                {
                    string symbol = n.Role == PlanPreviewModel.Kind.Craft ? "plan_tree_craft" : n.Role == PlanPreviewModel.Kind.Stored ? "plan_tree_stock" : "plan_tree_missing";
                    NeiSkin.TreeFrame(icon, symbol, Color.white);
                    if (hit == i) Tip(card.Title, card.Note);
                }
                DrawTreeCount(icon, state.Counts[i], z);
            }
        }
        finally { GUI.EndGroup(); }
    }

    // GuiCraftingTree uses half-scale, bottom-right white counts and a four-character SI form.
    // Pick the IMGUI font size in screen units so clipping and pointing stay in the same space.
    private static readonly Dictionary<int, GUIStyle> TreeCountStyles = new();
    private static readonly GUIContent TreeCountContent = new();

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

    private static void DrawTreeCount(Rect icon, string text, float z)
    {
        int size = Mathf.Max(1, Mathf.RoundToInt(6 * z));
        if (!TreeCountStyles.TryGetValue(size, out var style))
        {
            style = new GUIStyle { fontSize = size, alignment = TextAnchor.LowerRight, clipping = TextClipping.Overflow };
            TreeCountStyles.Add(size, style);
        }
        TreeCountContent.text = text;
        var rect = new Rect(icon.x - 3*z, icon.y + 6*z, icon.width + 3*z, 11*z);
        style.normal.textColor = Color.black;
        rect.position += new Vector2(.5f*z, .5f*z);
        style.Draw(rect, TreeCountContent, false, false, false, false);
        rect.position -= new Vector2(.5f*z, .5f*z);
        style.normal.textColor = Color.white;
        style.Draw(rect, TreeCountContent, false, false, false, false);
    }
}
