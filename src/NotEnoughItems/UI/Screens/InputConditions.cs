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
        .Where(input => Caption(input) != null)
        .GroupBy(input => (input.BrowseId, input.IsCatalyst, input.MinimumCondition, input.NoMaxCondition, input.RepairBelow))
        .Select(group => group.First()).ToArray();

    internal static string? Summary(IEnumerable<BookmarkChainBalanceAmount> slots)
    {
        var limits = slots.Select(slot => Caption(slot.Ingredient)).Where(text => text != null).Distinct();
        string text = string.Join(" / ", limits);
        return text.Length == 0 ? null : text;
    }
}
