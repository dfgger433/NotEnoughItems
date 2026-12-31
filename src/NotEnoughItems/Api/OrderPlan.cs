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
    /// <summary>Whether the terminal lists this pattern for ordering, independently of stock and player permissions.</summary>
    public bool IsOrderable => !ManualOnly && ResolvedRecipeId != null;
}

/// <summary>A material, retained tool, requirement or product in a plan snapshot.</summary>
public sealed class OrderAmount
{
    internal OrderAmount(BookmarkChainBalanceAmount row)
    {
        ItemId = row.ItemId;
        BillItemId = row.BillItemId;
        Quantity = row.Quantity;
        NetQuantity = row.NetQuantity;
        AvailableQuantity = row.AvailableQuantity;
        PlannedSupply = row.PlannedSupply;
        IsLiquid = row.IsLiquid;
        IsCatalyst = row.IsCatalyst;
        IsRequirement = row.IsRequirement;
        IngredientIndex = row.IngredientIndex;
        MinimumCondition = row.Ingredient?.MinimumCondition;
        MaximumConditionExclusive = row.Ingredient?.RepairBelow ??
            (row.Ingredient?.NoMaxCondition == true ? RecipeIngredient.NativeNoMax : (float?)null);
        ConditionCost = row.Ingredient?.ConditionCost;
    }

    /// <summary>Browse ID of the item, liquid or unsatisfied requirement.</summary>
    public string ItemId { get; }
    /// <summary>Bill grouping ID, which may differ from ItemId for a shared tool requirement.</summary>
    public string BillItemId { get; }
    /// <summary>Units in this row (mL for liquids).</summary>
    public double Quantity { get; }
    /// <summary>External input or remaining step output; categorized quantity on summary rows.</summary>
    public double NetQuantity { get; }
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
    /// <summary>Minimum input condition as a fraction, or null without an ingredient.</summary>
    public float? MinimumCondition { get; }
    /// <summary>Exclusive condition limit for damaged or repair inputs, or null if unrestricted.</summary>
    public float? MaximumConditionExclusive { get; }
    /// <summary>Explicit condition cost per use, or null when no override was specified.</summary>
    public float? ConditionCost { get; }

    internal static IReadOnlyList<OrderAmount> Copy(IEnumerable<BookmarkChainBalanceAmount> rows) =>
        Array.AsReadOnly(rows.Select(row => new OrderAmount(row)).ToArray());
}

/// <summary>One recipe in execution order, without references to live game objects.</summary>
public sealed class OrderStep
{
    internal OrderStep(BookmarkChainBalanceStep step)
    {
        EntryIndex = step.EntryIndex;
        Source = step.Recipe.Source;
        RecipeId = step.Recipe.Id;
        Batches = step.Batches;
        IsResult = step.IsResult;
        Inputs = OrderAmount.Copy(step.Inputs);
        Outputs = OrderAmount.Copy(step.Outputs);
    }

    /// <summary>Route key used by links and diagnostics. Not an index into Steps.</summary>
    public int EntryIndex { get; }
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

/// <summary>One allocation in an order, including allocations to the final reservation.</summary>
public sealed class OrderLink
{
    internal OrderLink(BookmarkChainBalanceLink link)
    {
        ProducerEntryIndex = link.ProducerEntryIndex;
        ConsumerEntryIndex = link.ConsumerEntryIndex;
        ItemId = link.ItemId;
        Quantity = link.Quantity;
        FromCarried = link.FromCarried;
        IsCatalyst = link.IsCatalyst;
    }

    /// <summary>Producing step key, or null for inventory.</summary>
    public int? ProducerEntryIndex { get; }
    /// <summary>Consuming step key, or null for a reservation.</summary>
    public int? ConsumerEntryIndex { get; }
    /// <summary>Allocated browse ID.</summary>
    public string ItemId { get; }
    /// <summary>Allocated units or mL.</summary>
    public double Quantity { get; }
    /// <summary>Whether the planner marked this allocation as carried stock.</summary>
    public bool FromCarried { get; }
    /// <summary>Whether the consumer retains this input.</summary>
    public bool IsCatalyst { get; }
}

/// <summary>A row of the terminal material list, including intermediate products and retained tools.</summary>
public sealed class OrderMaterial
{
    internal OrderMaterial(PlanPreviewModel.Material row)
    {
        ItemId = row.Amount.ItemId;
        RecipeId = row.RecipeId;
        IsCatalyst = row.Amount.IsCatalyst;
        IsLiquid = row.Amount.IsLiquid;
        IsRequirement = row.Amount.IsRequirement;
        Stored = row.Stored;
        Craft = row.Craft;
        Missing = row.Missing;
        Startup = row.Startup;
        Batches = row.Batches;
    }

    /// <summary>Browse ID of this item or requirement.</summary>
    public string ItemId { get; }
    /// <summary>Related recipe ID, or null when absent or ambiguous.</summary>
    public string? RecipeId { get; }
    /// <summary>True for a retained tool row.</summary>
    public bool IsCatalyst { get; }
    /// <summary>True for amounts in mL.</summary>
    public bool IsLiquid { get; }
    /// <summary>True for an unresolved generic requirement.</summary>
    public bool IsRequirement { get; }
    /// <summary>Stock assigned to this row.</summary>
    public double Stored { get; }
    /// <summary>Planned production in units or mL.</summary>
    public double Craft { get; }
    /// <summary>External shortfall.</summary>
    public double Missing { get; }
    /// <summary>Shortfall needed to start the chain.</summary>
    public double Startup { get; }
    /// <summary>Whole batches of the contributing producers.</summary>
    public long Batches { get; }
}

/// <summary>Non-localized planner issue with its optional route and recipe context.</summary>
public sealed class OrderDiagnostic
{
    internal OrderDiagnostic(BookmarkChainDiagnostic issue)
    {
        Code = issue.Code.ToString();
        EntryIndex = issue.EntryIndex;
        ItemId = issue.ItemId;
        RecipeId = issue.RecipeId;
    }

    /// <summary>Code also present in OrderPlan.Diagnostics.</summary>
    public string Code { get; }
    /// <summary>Related route key when known.</summary>
    public int? EntryIndex { get; }
    /// <summary>Related item ID, empty if unspecified.</summary>
    public string ItemId { get; }
    /// <summary>Related recipe ID, empty if unspecified.</summary>
    public string RecipeId { get; }
}

/// <summary>Immutable order review. This snapshot cannot be submitted as authorization to craft.</summary>
public sealed class OrderPlan
{
    internal OrderPlan(string id, int quantity, BookmarkChainBalanceResult plan, string? block, bool autoMaterials, int blockedEntry)
    {
        OutputId = id;
        Quantity = quantity;
        StartBlock = block;
        StartBlockEntryIndex = blockedEntry;
        AutoMaterials = autoMaterials;
        Steps = Array.AsReadOnly(plan.Steps.Select(step => new OrderStep(step)).ToArray());
        TotalBatches = Steps.Sum(step => (long)step.Batches);
        Results = OrderAmount.Copy(plan.Results);
        Links = Array.AsReadOnly(plan.Links.Select(link => new OrderLink(link)).ToArray());
        Materials = Array.AsReadOnly(PlanPreviewModel.Summarize(plan).Select(row => new OrderMaterial(row)).ToArray());
        Inputs = OrderAmount.Copy(plan.Inputs);
        Missing = OrderAmount.Copy(plan.Missing);
        ExternalShortages = OrderAmount.Copy(plan.ExternalShortages);
        StartupShortages = OrderAmount.Copy(plan.StartupShortages);
        Surplus = OrderAmount.Copy(plan.Surplus);
        DiagnosticDetails = Array.AsReadOnly(plan.Diagnostics.Select(issue => new OrderDiagnostic(issue)).ToArray());
        Diagnostics = Array.AsReadOnly(DiagnosticDetails.Select(issue => issue.Code).ToArray());
    }

    /// <summary>Typed output browse ID.</summary>
    public string OutputId { get; }
    /// <summary>New output requested, in units or mL, not batches.</summary>
    public int Quantity { get; }
    /// <summary>First terminal start restriction, or null when ready at calculation time.</summary>
    public string? StartBlock { get; }
    /// <summary>Route key of the blocked step, or -1 for a global block or no block.</summary>
    public int StartBlockEntryIndex { get; }
    /// <summary>Total batches including intermediate steps.</summary>
    public long TotalBatches { get; }
    /// <summary>Whether planned choices need multiplayer matching against synchronized items and host validation.</summary>
    public bool AutoMaterials { get; }
    /// <summary>Planned recipe executions, in order.</summary>
    public IReadOnlyList<OrderStep> Steps { get; }
    /// <summary>Requested result reservations, not gross production.</summary>
    public IReadOnlyList<OrderAmount> Results { get; }
    /// <summary>Material allocations keyed by OrderStep.EntryIndex.</summary>
    public IReadOnlyList<OrderLink> Links { get; }
    /// <summary>Terminal list projection of the same allocation.</summary>
    public IReadOnlyList<OrderMaterial> Materials { get; }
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
    /// <summary>Planner context in the same order as Diagnostics.</summary>
    public IReadOnlyList<OrderDiagnostic> DiagnosticDetails { get; }
}
