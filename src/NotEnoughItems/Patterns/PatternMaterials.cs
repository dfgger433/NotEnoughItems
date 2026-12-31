using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

internal sealed class PatternMaterial(RecipeIngredient input, double quantity, int index)
{
    internal RecipeIngredient Input { get; } = input;
    internal int Index { get; } = index;
    internal SlotQuantity Count { get; } = new(quantity, input.IsLiquid);
}

// A pattern describes one batch, independent of the current player's inventory.
internal sealed class PatternMaterials
{
    private readonly int _revision;
    private readonly IReadOnlyList<RecipePattern> _patterns;
    private readonly Recipe _recipe;
    private readonly string _output;
    internal double Yield { get; }
    internal PatternMaterial[] Inputs { get; }
    internal PatternMaterial[] Raw { get; } = Array.Empty<PatternMaterial>();
    internal int[] OutputIndices { get; }

    internal bool Matches(Catalog catalog, RecipePatternLibrary library, Recipe recipe, string output) =>
        _revision == catalog.Revision && ReferenceEquals(_patterns, library.Patterns) &&
        ReferenceEquals(_recipe, recipe) && Catalog.SameId(_output, output);

    internal PatternMaterials(Catalog catalog, RecipePatternLibrary library, Recipe recipe, string output)
    {
        _recipe = recipe;
        _output = output;
        _revision = catalog.Revision;
        _patterns = library.Patterns;
        Inputs = Direct(recipe);
        // Keep the encoded product first, but preserve individual provider slots and their original indices.
        bool Target(int i) => Catalog.SameId(recipe.Outputs[i].BrowseId, output);
        OutputIndices = Enumerable.Range(0, recipe.Outputs.Count).Where(i => recipe.Outputs[i].Amount > 0)
            .OrderByDescending(Target).ToArray();
        Yield = OutputIndices.Where(Target).Sum(i => (double)recipe.Outputs[i].Amount);
        if (Yield >= 1 && !recipe.IsRepair)
        {
            // Any positive integer target up to the yield plans exactly one batch.
            var plan = PatternOrderPlanner.Plan(catalog, library, output, 1);
            if (plan.Steps.Count > 1)
            {
                var rawInputs = new List<PatternMaterial>();
                foreach (var raw in plan.Inputs)
                    if (raw.Ingredient is { } input && raw.Quantity > raw.PlannedSupply)
                        rawInputs.Add(new PatternMaterial(input, raw.Quantity - raw.PlannedSupply, -1));
                Raw = rawInputs.ToArray();
            }
        }
    }

    internal static PatternMaterial[] Direct(Recipe recipe) => recipe.Inputs
        .Select((input, index) => (Input: input.ForRepair(recipe), Index: index))
        .GroupBy(slot =>
        {
            var i = slot.Input;
            return (i.BrowseId.ToUpperInvariant(), i.IsLiquid, i.IsCatalyst, i.MinimumCondition, i.NoMaxCondition,
                i.RepairBelow, i.IgnoredItemId.ToUpperInvariant(), i.QualityId.ToUpperInvariant(),
                Strength: i.MatchesAny && i.QualityId.Length > 0 ? i.Amount : 0,
                i.ConditionCost, i.ConditionDeltaPercent, i.Badge, i.TooltipExtra);
        })
        .Select(group =>
        {
            var (input, index) = group.First();
            // A solid quality is a minimum strength per slot, not a number of copies.
            double units = input.IsCatalyst ? 1 : input.MatchesAny && !input.IsLiquid && input.QualityId.Length > 0
                ? group.Count() : group.Sum(s => (double)s.Input.Amount);
            return new PatternMaterial(input, units, index);
        }).ToArray();
}
