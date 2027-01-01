using System;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>One NEI repaint or pointer event. All coordinates use NEI's scaled, top-left IMGUI space.</summary>
public readonly struct UiContext
{
    internal UiContext(Rect viewport, Rect host, Rect bookmarks, Rect catalog, float scale, bool chinese,
        bool orderMode, bool modalOpen, bool crafting, EventType type, Vector2 pointer, int button,
        Vector2 delta, EventModifiers modifiers)
    {
        Viewport = viewport;
        Host = host;
        Bookmarks = bookmarks;
        Catalog = catalog;
        Scale = scale;
        Chinese = chinese;
        OrderMode = orderMode;
        ModalOpen = modalOpen;
        IsCrafting = crafting;
        Type = type;
        Pointer = pointer;
        Button = button;
        Delta = delta;
        Modifiers = modifiers;
    }

    /// <summary>Full available GUI area.</summary>
    public Rect Viewport { get; }
    /// <summary>Bounds of the underlying game surface.</summary>
    public Rect Host { get; }
    /// <summary>Bookmark panel bounds, or an empty rectangle when hidden.</summary>
    public Rect Bookmarks { get; }
    /// <summary>Catalog panel bounds, or an empty rectangle when hidden.</summary>
    public Rect Catalog { get; }
    /// <summary>Screen pixels per NEI GUI unit, already applied to the drawing matrix.</summary>
    public float Scale { get; }
    /// <summary>Whether NEI is displaying its Chinese interface.</summary>
    public bool Chinese { get; }
    /// <summary>Whether order mode is active.</summary>
    public bool OrderMode { get; }
    /// <summary>Whether a foreground NEI view is open.</summary>
    public bool ModalOpen { get; }
    /// <summary>Whether the game crafting panel is active.</summary>
    public bool IsCrafting { get; }
    /// <summary>Repaint for drawing, or MouseDown, MouseUp, MouseDrag or ScrollWheel for input.</summary>
    public EventType Type { get; }
    /// <summary>Current pointer position.</summary>
    public Vector2 Pointer { get; }
    /// <summary>Mouse button index for button events (zero is left).</summary>
    public int Button { get; }
    /// <summary>Wheel or drag delta reported by Unity.</summary>
    public Vector2 Delta { get; }
    /// <summary>Modifier flags for this event.</summary>
    public EventModifiers Modifiers { get; }
}

/// <summary>Registers IMGUI overlays on the visible NEI window, below tooltips. Main thread only.</summary>
public static class UiApi
{
    private sealed class Layer(Func<UiContext, Rect> draw, Func<UiContext, bool>? interact)
    {
        internal readonly Func<UiContext, Rect> Draw = draw;
        internal readonly Func<UiContext, bool>? Interact = interact;
        internal Rect Bounds;
    }

    private static readonly ApiRegistry<Layer> Layers = new("ui");

    /// <summary>Major version of this API contract.</summary>
    public static int ApiVersion => 1;

    /// <summary>Registers or replaces a layer in stable paint order. Settings, help and layout editing suspend it.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    /// <param name="id">Local layer key. Both keys are trimmed and compared case-insensitively.</param>
    /// <param name="draw">Paint using fixed rectangles on Repaint. Return the interactive rectangle or default for none.
    /// Do not use GUILayout, take focus, mutate shared skins or leave GUI groups unbalanced.</param>
    /// <param name="interact">Optional pointer handler inside the last successfully painted rectangle. Topmost first;
    /// return true to consume the IMGUI event. Use <see cref="NeiApi.TryDefer"/> for actions changing NEI state.</param>
    /// <exception cref="ArgumentException">A key is blank.</exception>
    /// <exception cref="ArgumentNullException">The drawing callback is null.</exception>
    public static void Register(string source, string id, Func<UiContext, Rect> draw, Func<UiContext, bool>? interact = null) =>
        Layers.Register(source, id, draw == null ? null! : new Layer(draw, interact));

    /// <summary>Removes a layer and its interactive region.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    /// <param name="id">Local layer key.</param>
    /// <returns>True if the layer existed.</returns>
    public static bool Remove(string source, string id) => Layers.Remove(source, id ?? string.Empty);

    /// <summary>Removes all layers and interactive regions owned by one plugin.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    public static void ClearSource(string source) => Layers.Remove(source);

    internal static bool Active => Layers.Snapshot.Length != 0;

    internal static void ResetBounds()
    {
        foreach (var entry in Layers.Snapshot) entry.Value.Bounds = default;
    }

    internal static bool Hit(Vector2 pointer)
    {
        foreach (var entry in Layers.Snapshot)
            if (entry.Value.Bounds.Contains(pointer)) return true;
        return false;
    }

    internal static bool Dispatch(UiContext context)
    {
        if (NeiApi.Busy) return false;
        var entries = Layers.Snapshot;
        if (context.Type == EventType.Repaint)
        {
            foreach (var entry in entries)
            {
                entry.Value.Bounds = default;
                Rect bounds = default;
                if (!Layers.Invoke(entry, layer => ApiGui.Invoke(() => bounds = layer.Draw(context))) ||
                    entry.Value.Interact == null || !(bounds.width > 0 && bounds.height > 0)) continue;
                if (!float.IsFinite(bounds.xMax) || !float.IsFinite(bounds.yMax))
                {
                    NeiApi.Trace("ui", "bounds", entry.Source, entry.Id, "invalid_bounds");
                    continue;
                }
                var view = context.Viewport;
                entry.Value.Bounds = Rect.MinMaxRect(Math.Max(view.xMin, bounds.xMin), Math.Max(view.yMin, bounds.yMin),
                    Math.Min(view.xMax, bounds.xMax), Math.Min(view.yMax, bounds.yMax));
            }
            return false;
        }
        if (context.Type is not (EventType.MouseDown or EventType.MouseUp or EventType.MouseDrag or EventType.ScrollWheel))
            return false;
        for (int i = entries.Length - 1; i >= 0; i--)
        {
            var entry = entries[i];
            if (!entry.Value.Bounds.Contains(context.Pointer)) continue;
            bool handled = false;
            if (Layers.Invoke(entry, layer => ApiGui.Invoke(() => handled = layer.Interact!(context))) && handled)
            {
                NeiApi.Trace("ui", "interact", entry.Source, entry.Id);
                return true;
            }
        }
        return false;
    }
}

// The same boundary protects display-only tooltip callbacks. No Unity calls for detached hosts.
internal static class ApiGui
{
    internal static void Invoke(Action callback)
    {
        if (NeiApi.Window == null) callback();
        else InvokeInGui(callback);
    }

    private static void InvokeInGui(Action callback)
    {
        var original = Event.current;
        var matrix = GUI.matrix;
        var color = GUI.color;
        var content = GUI.contentColor;
        var background = GUI.backgroundColor;
        var skin = GUI.skin;
        var tooltip = GUI.tooltip;
        int depth = GUI.depth, hot = GUIUtility.hotControl, keyboard = GUIUtility.keyboardControl;
        bool enabled = GUI.enabled, changed = GUI.changed;
        try
        {
            // Use() or edits by an extension must not mutate the host event, even on failure.
            Event.current = new Event(original);
            callback();
        }
        finally
        {
            Event.current = original;
            if (!ReferenceEquals(GUI.skin, skin)) GUI.skin = skin;
            GUI.matrix = matrix;
            GUI.color = color;
            GUI.contentColor = content;
            GUI.backgroundColor = background;
            GUI.tooltip = tooltip;
            GUI.depth = depth;
            GUI.enabled = enabled;
            GUI.changed = changed;
            if (GUIUtility.hotControl != hot) GUIUtility.hotControl = hot;
            if (GUIUtility.keyboardControl != keyboard) GUIUtility.keyboardControl = keyboard;
        }
    }
}
