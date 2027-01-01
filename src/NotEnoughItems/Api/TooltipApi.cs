using System;

namespace NotEnoughItems;

/// <summary>Read-only NEI hover text after any recipe, order and earlier general providers.</summary>
public sealed class TooltipContext
{
    internal TooltipContext(string kind, string? itemId, string title, string details, string description,
        bool expanded, bool chinese)
    {
        Kind = kind;
        ItemId = itemId;
        Title = title;
        Details = details;
        Description = description;
        Expanded = expanded;
        Chinese = chinese;
    }

    /// <summary>Stable origin: item, bookmark, chain, recipe, plan, candidate, bookmark_help or control.</summary>
    public string Kind { get; }
    /// <summary>Typed browse ID when known, independent of whether the ID footer is visible.</summary>
    public string? ItemId { get; }
    /// <summary>Current heading, including changes from earlier providers.</summary>
    public string Title { get; }
    /// <summary>Current NEI annotations or control help. Does not include the native description.</summary>
    public string Details { get; }
    /// <summary>Read-only native or catalog description; empty for ordinary control help.</summary>
    public string Description { get; }
    /// <summary>Whether the item's expanded description was requested.</summary>
    public bool Expanded { get; }
    /// <summary>Whether NEI is displaying its Chinese interface.</summary>
    public bool Chinese { get; }
}

/// <summary>Extends visible NEI tooltips without changing catalog, native inventory or clipboard data.</summary>
public static class TooltipApi
{
    private static readonly ApiRegistry<Func<TooltipContext, PlanTooltipOverlay?>> Providers = new("tooltip");

    /// <summary>Major version of this API contract.</summary>
    public static int ApiVersion => 1;

    /// <summary>Registers or replaces a display-only provider on the Unity main thread, in stable order.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    /// <param name="id">Local provider key. Both keys are trimmed and compared case-insensitively.</param>
    /// <param name="provider">Return null for no change, or replace/append the heading and NEI annotations.
    /// Called on repaint; keep it fast and free of side effects. A failure skips only this provider.</param>
    /// <exception cref="ArgumentException">A key is blank.</exception>
    /// <exception cref="ArgumentNullException">The provider is null.</exception>
    public static void Register(string source, string id, Func<TooltipContext, PlanTooltipOverlay?> provider) =>
        Providers.Register(source, id, provider);

    /// <summary>Removes one general tooltip provider, leaving plan-specific providers intact.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    /// <param name="id">Local provider key.</param>
    /// <returns>True if the provider existed.</returns>
    public static bool Remove(string source, string id) => Providers.Remove(source, id ?? string.Empty);

    /// <summary>Removes all general tooltip providers owned by one plugin.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    public static void ClearSource(string source) => Providers.Remove(source);

    internal static (string Title, string Details) Customize(string kind, string? itemId, string title,
        string details, string description, bool expanded, bool chinese)
    {
        var entries = Providers.Snapshot;
        if (entries.Length == 0 || NeiApi.Busy) return (title, details);
        foreach (var entry in entries)
        {
            var context = new TooltipContext(kind, itemId, title, details, description, expanded, chinese);
            PlanTooltipOverlay? overlay = null;
            if (Providers.Invoke(entry, provider => ApiGui.Invoke(() => overlay = provider(context))) && overlay != null)
                (title, details) = overlay.Apply(title, details);
        }
        return (title, details);
    }
}
