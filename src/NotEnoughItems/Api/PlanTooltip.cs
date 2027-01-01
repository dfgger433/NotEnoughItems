using System;
using System.Collections.Generic;

namespace NotEnoughItems;

/// <summary>Read-only hover snapshot for a recipe slot, material card or dependency node.</summary>
public sealed class PlanTooltipContext
{
    internal PlanTooltipContext(string title, string details, string? targetId, int targetQuantity,
        string itemId, string? recipeId, string role, double quantity, double stored, double craft,
        double missing, double startup, bool isLiquid, int slotIndex, int entryIndex, long batches,
        bool isCatalyst, bool isRequirement)
    {
        Title = title;
        Details = details;
        TargetId = targetId;
        TargetQuantity = targetQuantity;
        ItemId = itemId;
        RecipeId = recipeId;
        Role = role;
        Quantity = quantity;
        Stored = stored;
        Craft = craft;
        Missing = missing;
        Startup = startup;
        IsLiquid = isLiquid;
        SlotIndex = slotIndex;
        EntryIndex = entryIndex;
        Batches = batches;
        IsCatalyst = isCatalyst;
        IsRequirement = isRequirement;
    }

    /// <summary>Current title, including changes from previous providers.</summary>
    public string Title { get; }
    /// <summary>Current body, including changes from previous providers.</summary>
    public string Details { get; }
    /// <summary>Typed order output ID, or null for recipes and bookmark plans.</summary>
    public string? TargetId { get; }
    /// <summary>Requested output units (mL for liquids) when TargetId is present.</summary>
    public int TargetQuantity { get; }
    /// <summary>Typed ID of the hovered item, liquid or requirement.</summary>
    public string ItemId { get; }
    /// <summary>Related recipe ID when available.</summary>
    public string? RecipeId { get; }
    /// <summary>Non-localized role: input, tool, output, material, request, craft, stored, missing or target.</summary>
    public string Role { get; }
    /// <summary>Zero-based recipe input or output index, or -1 for a non-slot hover.</summary>
    public int SlotIndex { get; }
    /// <summary>Route key of the associated tree step, or -1 when not associated with a step.</summary>
    public int EntryIndex { get; }
    /// <summary>Producer batches for a material, associated step batches for a tree node, otherwise zero.</summary>
    public long Batches { get; }
    /// <summary>Whether the hovered input or plan row represents a retained tool.</summary>
    public bool IsCatalyst { get; }
    /// <summary>Whether this is a generic recipe input or unresolved plan requirement.</summary>
    public bool IsRequirement { get; }
    /// <summary>Quantity represented by this card or node.</summary>
    public double Quantity { get; }
    /// <summary>Amount supplied from storage.</summary>
    public double Stored { get; }
    /// <summary>Amount to craft.</summary>
    public double Craft { get; }
    /// <summary>Missing amount.</summary>
    public double Missing { get; }
    /// <summary>Startup shortage.</summary>
    public double Startup { get; }
    /// <summary>True when the hovered quantities are in mL.</summary>
    public bool IsLiquid { get; }
}

/// <summary>Display-only changes to a plan tooltip. Each field can be changed independently.</summary>
public sealed class PlanTooltipOverlay
{
    /// <summary>Replaces text first, then appends to the result.</summary>
    /// <param name="title">Replacement title, or null to keep the current one.</param>
    /// <param name="details">Replacement body, or null to keep the current one. Empty clears it.</param>
    /// <param name="appendTitle">Additional title text separated by a space.</param>
    /// <param name="appendDetails">Additional body text on a new line.</param>
    public PlanTooltipOverlay(string? title = null, string? details = null, string? appendTitle = null,
        string? appendDetails = null)
    {
        Title = title;
        Details = details;
        AppendTitle = appendTitle;
        AppendDetails = appendDetails;
    }

    /// <summary>Optional replacement title.</summary>
    public string? Title { get; }
    /// <summary>Optional replacement body.</summary>
    public string? Details { get; }
    /// <summary>Optional title suffix.</summary>
    public string? AppendTitle { get; }
    /// <summary>Optional body suffix.</summary>
    public string? AppendDetails { get; }

    internal (string Title, string Details) Apply(string title, string details) =>
        (Append(Title ?? title, AppendTitle, " "), Append(Details ?? details, AppendDetails, "\n"));

    private static string Append(string text, string? extra, string separator) =>
        string.IsNullOrWhiteSpace(extra) ? text : text.Length == 0 ? extra : text + separator + extra;
}

// Copy only on registration changes. A callback can remove itself without invalidating a repaint.
internal sealed class PlanTooltipRegistry(string area)
{
    internal (string Source, Func<PlanTooltipContext, PlanTooltipOverlay?> Provider)[] Snapshot { get; private set; } =
        Array.Empty<(string, Func<PlanTooltipContext, PlanTooltipOverlay?>)>();

    internal void Register(string source, Func<PlanTooltipContext, PlanTooltipOverlay?> provider)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("A provider ID is required.", nameof(source));
        if (provider == null) throw new ArgumentNullException(nameof(provider));
        string owner = source.Trim();
        var entries = new List<(string Source, Func<PlanTooltipContext, PlanTooltipOverlay?> Provider)>(Snapshot);
        int index = entries.FindIndex(entry => Catalog.SameId(entry.Source, owner));
        if (index < 0) entries.Add((owner, provider));
        else entries[index] = (owner, provider);
        Snapshot = entries.ToArray();
        NeiApi.Trace(area, index < 0 ? "register" : "replace", owner, "plan_tooltip");
    }

    internal IEnumerable<string> Describe()
    {
        foreach (var entry in Snapshot) yield return NeiApi.Registration(area, entry.Source, "plan_tooltip");
    }

    internal bool Remove(string source)
    {
        if (string.IsNullOrWhiteSpace(source) || Snapshot.Length == 0) return false;
        string owner = source.Trim();
        int count = Snapshot.Length;
        Snapshot = Array.FindAll(Snapshot, entry => !Catalog.SameId(entry.Source, owner));
        if (Snapshot.Length != count) NeiApi.Trace(area, "remove", owner, "plan_tooltip");
        return Snapshot.Length != count;
    }
}

internal static class PlanTooltip
{
    internal static PlanTooltipRegistry Orders { get; } = new("orders");
    internal static bool IsCustomizing { get; private set; }

    internal static (string Title, string Details) Customize(string title, string details, string? targetId,
        int targetQuantity, string itemId, string? recipeId, string role, double quantity, double stored,
        double craft, double missing, double startup, bool isLiquid, int slotIndex = -1,
        int entryIndex = -1, long batches = 0, bool isCatalyst = false, bool isRequirement = false)
    {
        var recipes = Catalog.Shared.PlanTooltips.Snapshot;
        var orders = Orders.Snapshot;
        if (IsCustomizing || recipes.Length == 0 && (targetId == null || orders.Length == 0)) return (title, details);

        IsCustomizing = true;
        try
        {
            Apply(recipes);
            if (targetId != null) Apply(orders);
            return (title, details);
        }
        finally { IsCustomizing = false; }

        void Apply((string Source, Func<PlanTooltipContext, PlanTooltipOverlay?> Provider)[] entries)
        {
            foreach (var (source, provider) in entries)
            {
                try
                {
                    var overlay = provider(new PlanTooltipContext(title, details, targetId, targetQuantity, itemId,
                        recipeId, role, quantity, stored, craft, missing, startup, isLiquid, slotIndex,
                        entryIndex, batches, isCatalyst, isRequirement));
                    if (overlay != null) (title, details) = overlay.Apply(title, details);
                }
                catch (Exception error)
                {
                    NeiApi.Trace(ReferenceEquals(entries, orders) ? "orders" : "recipes", "callback_error",
                        source, "plan_tooltip", error.GetType().Name);
                }
            }
        }
    }
}
