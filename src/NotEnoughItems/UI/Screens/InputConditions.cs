using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

/// <summary>Condition limits belong to consuming slots, not to the products that supply them.</summary>
internal static class InputConditions
{
    internal static string? Caption(RecipeIngredient? input) => input is { IsLiquid: false }
        ? SlotConditionLayout.Format(input.MinimumCondition, input.RepairBelow ?? (input.NoMaxCondition ? RecipeIngredient.NativeNoMax : (float?)null))
        : null;

    internal static RecipeIngredient[] ForRecipe(Recipe recipe) => recipe.Inputs
        .Select(input => input.ForRepair(recipe))
        .Where(input => Caption(input) != null || SlotDecoration.For(input).Details != null)
        .GroupBy(input => (input.BrowseId, input.IsCatalyst, input.MinimumCondition, input.NoMaxCondition, input.RepairBelow,
            input.ConditionDeltaPercent, input.ConditionCost, input.Badge, input.TooltipExtra))
        .Select(group => group.First()).ToArray();

    internal static string? Summary(IEnumerable<BookmarkChainBalanceAmount> slots)
    {
        var limits = slots.Select(slot => Caption(slot.Ingredient)).Where(text => text != null).Distinct();
        string text = string.Join(" / ", limits);
        return text.Length == 0 ? null : text;
    }
}

internal readonly struct SlotDecoration(string? badge, string? details)
{
    internal string? Badge { get; } = badge;
    internal string? Details { get; } = details;

    internal SlotDecoration Merge(SlotDecoration other)
    {
        if (other.Details == null && other.Badge == null) return this;
        var text = Details == other.Details ? Details : Append(Details, other.Details);
        return new(string.IsNullOrEmpty(Badge) ? other.Badge : Badge, text);
    }

    internal static SlotDecoration Inputs(IEnumerable<BookmarkChainBalanceAmount> slots) => slots
        .Where(slot => slot.Ingredient != null).Select(slot => For(slot.Ingredient!)).Distinct()
        .Aggregate(default(SlotDecoration), (combined, next) => combined.Merge(next));

    internal static SlotDecoration Output(Recipe recipe, string id)
    {
        foreach (var output in recipe.Outputs)
            if (Catalog.SameId(output.BrowseId, id)) return For(output);
        return default;
    }

    internal static string? Append(string? text, string? line) => string.IsNullOrEmpty(line) ? text :
        string.IsNullOrEmpty(text) ? line : text + "\n" + line;

    internal static SlotDecoration For(RecipeIngredient input)
    {
        string? delta = input.IsLiquid ? null : SlotConditionLayout.Delta(input.ConditionDeltaPercent ?? -100f * input.ConditionCost);
        string? badge = input.Badge;
        // Older overlays often supplied the same wear twice: once as a delta and again as a badge.
        if (!input.IsLiquid && !string.IsNullOrEmpty(badge) && (badge == delta || badge == InputConditions.Caption(input) ||
            input.MinimumCondition > 0 && badge == SlotConditionLayout.Percent(input.MinimumCondition))) badge = null;
        return new(badge, Append(delta ?? badge, input.TooltipExtra));
    }

    internal static SlotDecoration For(RecipeOutput output)
    {
        string? delta = output.IsLiquid ? null : SlotConditionLayout.Delta(output.ConditionDeltaPercent);
        string? badge = output.Badge;
        if (!output.IsLiquid && !string.IsNullOrEmpty(badge) && (badge == delta ||
            output.Condition < 1f && badge == SlotConditionLayout.Percent(output.Condition))) badge = null;
        string? label = delta ?? badge;
        if (!output.IsLiquid && output.BaseCondition is float start)
        {
            string range = SlotConditionLayout.Percent(start) + " → " + SlotConditionLayout.Percent(output.Condition);
            if (badge == range)
            {
                badge = null;
                label = delta;
            }
            label = string.IsNullOrEmpty(label) ? range : range + " (" + label + ")";
        }
        return new(badge, Append(label, output.TooltipExtra));
    }
}
