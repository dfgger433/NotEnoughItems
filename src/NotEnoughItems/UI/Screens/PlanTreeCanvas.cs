using System;
using System.Collections.Generic;
using UnityEngine;

namespace NotEnoughItems;

// Coordinates are in GuiCraftingTree logical pixels. Only the viewport projection applies zoom.
internal sealed class PlanTreeCanvas
{
    internal const int Icon = 16, Pitch = 24, Frame = 24, Inset = 3;
    internal Vector2[] Positions { get; private set; } = Array.Empty<Vector2>();
    internal bool[] Visible { get; private set; } = Array.Empty<bool>();
    internal Vector2 Extent { get; private set; }
    internal Vector2 Scroll { get; private set; } = new(-8, -8);
    internal float Zoom { get; private set; } = 1f;
    internal bool Pressed { get; private set; }
    internal bool HidingAvailable { get; private set; }
    internal readonly HashSet<int> Folded = new();
    // Bucket visible edges once per layout. Shared segments are painted from normal to missing.
    internal readonly List<int>[] Paths = { new(), new(), new() };
    private Vector2 _start, _last;
    private int _pressedNode, _focus = -1;
    private bool _dragged;

    internal void Reset()
    {
        Folded.Clear();
        HidingAvailable = false;
        Zoom = 1f;
        Home();
    }

    internal void Home() { Scroll = new(-8, -8); Pressed = false; _focus = -1; }

    internal void Layout(IReadOnlyList<PlanPreviewModel.Node> nodes)
    {
        CancelPress();
        _focus = -1;
        foreach (var paths in Paths) paths.Clear();
        Positions = new Vector2[nodes.Count];
        Visible = new bool[nodes.Count];
        var widths = new int[nodes.Count];
        var nextX = new int[nodes.Count];
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            widths[i] = Math.Max(Pitch, widths[i]);
            int p = nodes[i].Parent;
            if (p >= 0 && !Folded.Contains(p)) widths[p] += widths[i];
        }
        int nextRootX = 0;
        Vector2 extent = default;
        for (int i = 0; i < nodes.Count; i++)
        {
            int p = nodes[i].Parent;
            if (p >= 0 && (!Visible[p] || Folded.Contains(p))) continue;
            Visible[i] = true;
            if (p >= 0) Paths[nodes[i].Alert == BookmarkSlotAlert.Missing ? 2 : nodes[i].HasMissing ? 1 : 0].Add(i);
            int x = p < 0 ? nextRootX : nextX[p];
            if (p < 0) nextRootX += widths[i]; else nextX[p] += widths[i];
            nextX[i] = x;
            float y = p < 0 ? 0 : Positions[p].y + Icon + (nodes[p].Role == PlanPreviewModel.Kind.Request ? 10 : 12);
            Positions[i] = new Vector2(x, y);
            extent.x = Math.Max(extent.x, x + Icon);
            extent.y = Math.Max(extent.y, y + Icon);
        }
        Extent = extent;
    }

    internal void GoTo(int index, IReadOnlyList<PlanPreviewModel.Node> nodes)
    {
        bool relayout = false;
        for (int p = nodes[index].Parent; p >= 0; p = nodes[p].Parent) relayout |= Folded.Remove(p);
        if (relayout) Layout(nodes);
        CancelPress();
        _focus = index;
        Scroll = Positions[index] - new Vector2(Icon, Icon);
    }

    internal void ToggleAvailable(IReadOnlyList<PlanPreviewModel.Node> nodes)
    {
        // Track the toolbar action separately: a search jump or a manual fold may change Folded.
        HidingAvailable = !HidingAvailable;
        Folded.Clear();
        if (HidingAvailable)
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].Role == PlanPreviewModel.Kind.Request && nodes[i].HasChildren && !nodes[i].HasMissing) Folded.Add(i);
        Layout(nodes);
        Home();
        if (nodes.Count != 0) _focus = 0;
    }

    internal Vector2 ToCanvas(Vector2 local) => local / Zoom + Scroll;
    internal Vector2 ToLocal(Vector2 world) => (world - Scroll) * Zoom;

    internal Rect NodeRect(int index)
    {
        Vector2 at = ToLocal(Positions[index] - new Vector2(Inset, Inset));
        return new Rect(at.x, at.y, Frame * Zoom, Frame * Zoom);
    }

    internal Rect FoldRect(int index)
    {
        if (!Folded.Contains(index)) return default;
        return new Rect(ToLocal(Positions[index] + new Vector2(3, 19)), Vector2.one * (4 * Zoom));
    }

    internal (Rect Trunk, Rect Branch, Rect Stem) Wire(int parent, int child, Vector2 size, float pixel)
    {
        var from = Positions[parent] + new Vector2(8, 18);
        var to = Positions[child] + new Vector2(8, -3);
        Vector2 a = ToLocal(from), b = ToLocal(to);
        float stroke = Math.Max(pixel, Zoom);
        if (a.x >= size.x || b.x + stroke <= 0 || a.y >= size.y || b.y + stroke <= 0) return default;
        // Endpoints can both be outside the viewport while the horizontal branch crosses it.
        Rect Clip(float x, float y, float right, float bottom) => RecipeListLayout.VisibleHit(
            Rect.MinMaxRect(x, y, right, bottom), new Rect(Vector2.zero, size), Vector2.zero);
        if (from.x == to.x) return (Clip(a.x, a.y, a.x + stroke, b.y + stroke), default, default);
        float joint = (Mathf.Floor((from.y + to.y) / 2) - Scroll.y) * Zoom;
        return (Clip(a.x, a.y, a.x + stroke, joint + stroke),
            Clip(a.x, joint, b.x + stroke, joint + stroke), Clip(b.x, joint, b.x + stroke, b.y + stroke));
    }

    internal (Rect Horizontal, Rect Vertical) Indicators(Vector2 size)
    {
        float w = Math.Min(Pitch, size.x), h = Math.Min(Pitch, size.y);
        float x = Mathf.Clamp01(Scroll.x / Math.Max(1, Extent.x)) * (size.x - w);
        float y = Mathf.Clamp01(Scroll.y / Math.Max(1, Extent.y)) * (size.y - h);
        return (new Rect(x, size.y - 2, w, 1), new Rect(size.x - 2, y, 1, h));
    }

    internal int Hit(Vector2 local)
    {
        for (int i = 0; i < Visible.Length; i++)
            if (Visible[i] && (NodeRect(i).Contains(local) || FoldRect(i).Contains(local))) return i;
        return -1;
    }

    internal void Clamp(Vector2 size)
    {
        // Search runs before the host supplies its viewport. Keep the usual inset where it
        // fits, but center the target on a cramped axis (e.g. an 8x node in a short panel).
        if (_focus >= 0)
        {
            var centered = Positions[_focus] + Vector2.one * (Frame / 2 - Inset) - size / (2 * Zoom);
            Scroll = Vector2.Max(Scroll, centered);
            _focus = -1;
        }
        Scroll = new(Mathf.Clamp(Scroll.x, -size.x / Zoom + 4, Extent.x - 4),
            Mathf.Clamp(Scroll.y, -size.y / Zoom + 4, Extent.y - 4));
    }

    internal void Wheel(Vector2 local, Vector2 size, int ticks, bool shift, bool control)
    {
        if (Pressed) _dragged = true;
        if (shift) Scroll -= new Vector2(ticks * size.x / (5f * Zoom), 0);
        else if (control)
        {
            Vector2 anchor = ToCanvas(local);
            Zoom = Mathf.Clamp(Zoom * (float)Math.Pow(1.4, ticks), .1f, 8f);
            Scroll = anchor - local / Zoom;
        }
        else Scroll -= new Vector2(0, ticks * size.y / (5f * Zoom));
        Clamp(size);
    }

    internal void Press(Vector2 local, int node)
    {
        Pressed = true;
        _dragged = false;
        _last = _start = local;
        _pressedNode = node;
    }

    internal void Move(Vector2 local, Vector2 size)
    {
        if (!Pressed || !_dragged && (local - _start).sqrMagnitude <= 9f) return;
        _dragged = true;
        Scroll -= (local - _last) / Zoom;
        _last = local;
        Clamp(size);
    }

    internal int Release(Vector2 local, Vector2 size)
    {
        if (!Pressed) return -1;
        Move(local, size);
        Pressed = false;
        return !_dragged && _pressedNode >= 0 && new Rect(Vector2.zero, size).Contains(local) && Hit(local) == _pressedNode ? _pressedNode : -1;
    }

    internal void CancelPress() => Pressed = false;
}
