using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

/// <summary>A saved pattern, including patterns that no longer match a loaded recipe.</summary>
public sealed class OrderPattern
{
    internal OrderPattern(RecipePattern pattern, Catalog catalog)
    {
        OutputId = pattern.OutputId;
        Source = pattern.Source;
        RecipeId = pattern.RecipeId;
        ResolvedRecipeId = pattern.Resolve(catalog)?.Id;
        ManualOnly = pattern.ManualOnly;
    }

    /// <summary>Typed output browse ID.</summary>
    public string OutputId { get; }
    /// <summary>Provider of the encoded recipe.</summary>
    public string Source { get; }
    /// <summary>Recipe ID at encoding time.</summary>
    public string RecipeId { get; }
    /// <summary>Current recipe ID after matching the formula, or null if unavailable.</summary>
    public string? ResolvedRecipeId { get; }
    /// <summary>True when the player has excluded this pattern from orders and automatic crafting.</summary>
    public bool ManualOnly { get; }
}

/// <summary>A material, retained tool, requirement or product in a plan snapshot.</summary>
public sealed class OrderAmount
{
    internal OrderAmount(BookmarkChainBalanceAmount row)
    {
        ItemId = row.ItemId;
        Quantity = row.Quantity;
        AvailableQuantity = row.AvailableQuantity;
        PlannedSupply = row.PlannedSupply;
        IsLiquid = row.IsLiquid;
        IsCatalyst = row.IsCatalyst;
        IsRequirement = row.IsRequirement;
        IngredientIndex = row.IngredientIndex;
    }

    /// <summary>Browse ID of the item, liquid or unsatisfied requirement.</summary>
    public string ItemId { get; }
    /// <summary>Units in this row (mL for liquids).</summary>
    public double Quantity { get; }
    /// <summary>Supply allocated to an input, including planned supply.</summary>
    public double AvailableQuantity { get; }
    /// <summary>Input supply allocated from other steps.</summary>
    public double PlannedSupply { get; }
    /// <summary>Whether the row is measured in mL.</summary>
    public bool IsLiquid { get; }
    /// <summary>Whether this input is retained.</summary>
    public bool IsCatalyst { get; }
    /// <summary>Whether the row describes a requirement rather than a concrete item.</summary>
    public bool IsRequirement { get; }
    /// <summary>Zero-based input slot, or -1 when not applicable.</summary>
    public int IngredientIndex { get; }

    internal static IReadOnlyList<OrderAmount> Copy(IEnumerable<BookmarkChainBalanceAmount> rows) =>
        Array.AsReadOnly(rows.Select(row => new OrderAmount(row)).ToArray());
}

/// <summary>One recipe in execution order, without references to live game objects.</summary>
public sealed class OrderStep
{
    internal OrderStep(BookmarkChainBalanceStep step)
    {
        Source = step.Recipe.Source;
        RecipeId = step.Recipe.Id;
        Batches = step.Batches;
        IsResult = step.IsResult;
        Inputs = OrderAmount.Copy(step.Inputs);
        Outputs = OrderAmount.Copy(step.Outputs);
    }

    /// <summary>Recipe provider.</summary>
    public string Source { get; }
    /// <summary>Current recipe ID.</summary>
    public string RecipeId { get; }
    /// <summary>Number of whole batches.</summary>
    public int Batches { get; }
    /// <summary>Whether the step produces the requested result.</summary>
    public bool IsResult { get; }
    /// <summary>Input slots with allocated supply.</summary>
    public IReadOnlyList<OrderAmount> Inputs { get; }
    /// <summary>Gross production, including coproducts.</summary>
    public IReadOnlyList<OrderAmount> Outputs { get; }
}

/// <summary>Immutable order review. This snapshot cannot be submitted as authorization to craft.</summary>
public sealed class OrderPlan
{
    internal OrderPlan(string id, int quantity, BookmarkChainBalanceResult plan, string? block, bool autoMaterials)
    {
        OutputId = id;
        Quantity = quantity;
        StartBlock = block;
        AutoMaterials = autoMaterials;
        Steps = Array.AsReadOnly(plan.Steps.Select(step => new OrderStep(step)).ToArray());
        Inputs = OrderAmount.Copy(plan.Inputs);
        Missing = OrderAmount.Copy(plan.Missing);
        ExternalShortages = OrderAmount.Copy(plan.ExternalShortages);
        StartupShortages = OrderAmount.Copy(plan.StartupShortages);
        Surplus = OrderAmount.Copy(plan.Surplus);
        Diagnostics = Array.AsReadOnly(plan.Diagnostics.Select(issue => issue.Code.ToString()).ToArray());
    }

    /// <summary>Typed output browse ID.</summary>
    public string OutputId { get; }
    /// <summary>New output requested, in units or mL, not batches.</summary>
    public int Quantity { get; }
    /// <summary>First terminal start restriction, or null when ready at calculation time.</summary>
    public string? StartBlock { get; }
    /// <summary>Whether planned choices need multiplayer matching against synchronized items and host validation.</summary>
    public bool AutoMaterials { get; }
    /// <summary>Planned recipe executions, in order.</summary>
    public IReadOnlyList<OrderStep> Steps { get; }
    /// <summary>External input bill, including retained tools.</summary>
    public IReadOnlyList<OrderAmount> Inputs { get; }
    /// <summary>All unmet allocations, including unmet result reservations.</summary>
    public IReadOnlyList<OrderAmount> Missing { get; }
    /// <summary>External material shortages in the terminal bill.</summary>
    public IReadOnlyList<OrderAmount> ExternalShortages { get; }
    /// <summary>Startup material shortages in the terminal bill.</summary>
    public IReadOnlyList<OrderAmount> StartupShortages { get; }
    /// <summary>Unused production.</summary>
    public IReadOnlyList<OrderAmount> Surplus { get; }
    /// <summary>Non-localized planner diagnostic codes.</summary>
    public IReadOnlyList<string> Diagnostics { get; }
}
