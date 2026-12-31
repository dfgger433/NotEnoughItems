using System.Reflection;
using NotEnoughItems;
using UnityEngine;

internal static class PlanTreeViewportTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run()
    {
        var assembly = typeof(Catalog).Assembly;
        var model = assembly.GetType("NotEnoughItems.PlanPreviewModel", true)!;
        var kind = model.GetNestedType("Kind", BindingFlags.NonPublic)!;
        var node = model.GetNestedType("Node", BindingFlags.NonPublic)!;
        var nodes = Array.CreateInstance(node, 4);
        void Add(int index, string role, int parent) => nodes.SetValue(Activator.CreateInstance(node, Instance, null,
            [Enum.Parse(kind, role), null, parent, 1d, -1], null), index);
        Add(0, "Request", -1);
        Add(1, "Stored", 0);
        Add(2, "Craft", 0);
        Add(3, "Missing", 0);
        node.GetProperty("HasMissing", Instance)!.SetValue(nodes.GetValue(2), true);

        var tint = assembly.GetType("NotEnoughItems.NeiWindow", true)!
            .GetMethod("TreeFrameTint", BindingFlags.Static | BindingFlags.NonPublic)!;
        Color Tint(int i, bool match = false, bool focus = false) =>
            (Color)tint.Invoke(null, [nodes.GetValue(i), match, focus])!;
        Check(Tint(0) == Color.white && Tint(1) == Color.white,
            "Normal request and operation frames must preserve the resource pack's original colors.");
        Check(Tint(2) != Color.white && Tint(3) != Color.white && Tint(2) != Tint(3) &&
            Tint(3, true) == Tint(0, true) && Tint(3, true, true) != Tint(3, true),
            "Blocked and missing frames remain distinct, with search and current match taking priority.");

        var type = assembly.GetType("NotEnoughItems.PlanTreeCanvas", true)!;
        var canvas = Activator.CreateInstance(type, true)!;
        object? Call(string name, params object[] args) => type.GetMethod(name, Instance)!.Invoke(canvas, args);
        var paths = (List<int>[])type.GetField("Paths", Instance)!.GetValue(canvas)!;
        var folded = (HashSet<int>)type.GetField("Folded", Instance)!.GetValue(canvas)!;
        Call("Layout", nodes);
        Check(paths[0].SequenceEqual([1]) && paths[1].SequenceEqual([2]) && paths[2].SequenceEqual([3]),
            "Overlapping wires must paint normal, blocked and missing paths in that order.");
        var size = new Vector2(32, 42);
        var origin = new Vector2(16, 16);
        var straight = ((Rect, Rect, Rect))Call("Wire", 0, 1, size, 1f)!;
        Check(straight == (new Rect(16, 26, 1, 6), default, default), "Straight wires have no redundant elbow.");
        Call("Press", origin, 0);
        Call("Move", origin - new Vector2(24, 0), size);
        var crossing = ((Rect, Rect, Rect))Call("Wire", 0, 3, size, 1f)!;
        Check(crossing == (default, new Rect(0, 28, 32, 1), default), "Keep the wire even when both endpoints are outside.");

        folded.Add(0);
        Call("Layout", nodes);
        Call("Home");
        var marker = (Rect)Call("FoldRect", 0)!;
        Check(paths.All(list => list.Count == 0) && (int)Call("Hit", new Vector2(marker.center.x, marker.yMax - .5f))! == 0,
            "The fold marker remains clickable past the frame, and folded paths disappear.");
        Check((int)Call("Hit", new Vector2(marker.xMax + 1, marker.yMax - .5f))! == -1,
            "The unpainted space beside the fold marker must not capture input.");

        Call("Wheel", origin, size, 40, false, true);
        Call("GoTo", 3, nodes);
        Call("Clamp", size);
        Check(!folded.Contains(0) && (int)Call("Hit", size / 2)! == 3, "A zoomed search result must land inside a small viewport.");
        var (horizontal, vertical) = ((Rect, Rect))Call("Indicators", size)!;
        Check(horizontal.width == 24 && horizontal.xMax <= size.x && vertical.height == 24 && vertical.yMax <= size.y,
            "Scroll indicators stay inside the viewport and do not scale with the tree.");
        Call("Press", size / 2, 3);
        Call("Wheel", size / 2, size, -1, false, true);
        Check((int)Call("Release", size / 2, size)! == -1, "Zooming while pressed must not also activate the node.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
