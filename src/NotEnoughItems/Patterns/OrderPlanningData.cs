using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

// The synchronous API resolves only the patterns it uses. UI jobs resolve on the main
// thread first: neither the live catalog's freshness checks nor native callbacks are thread safe.
internal sealed class OrderPlanningData
{
    private readonly Catalog? _catalog;
    private readonly RecipePatternLibrary? _library;
    private readonly Dictionary<string, RecipePattern> _patterns = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<RecipePattern, Recipe?> _recipes = new();
    private readonly Dictionary<string, CatalogItem> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<RecipeIngredient, IReadOnlyList<CatalogItem>> _matches = new();
    private readonly CatalogItem[] _ordered = Array.Empty<CatalogItem>();

    internal OrderPlanningData(Catalog catalog, RecipePatternLibrary library)
    {
        _catalog = catalog;
        _library = library;
    }

    internal OrderPlanningData(Catalog catalog, IReadOnlyList<RecipePattern> patterns)
    {
        foreach (var pattern in patterns)
        {
            _patterns[pattern.OutputId] = pattern;
            if (!pattern.ManualOnly) _recipes.Add(pattern, pattern.Resolve(catalog));
        }
        _ordered = catalog.Items.Where(i => !i.IsVirtual).Select(i => i.PlanningCopy()).ToArray();
        foreach (var item in _ordered) _items[item.BrowseId] = item;
    }

    internal IEnumerable<Recipe> Recipes => _recipes.Values.OfType<Recipe>().Distinct();
    internal RecipePattern? Find(string id) => _library != null ? _library.Find(id) : _patterns.GetValueOrDefault(id);
    internal RecipePattern? FindAutomatic(string id) => Find(id) is { ManualOnly: false } pattern ? pattern : null;
    internal Recipe? Resolve(RecipePattern pattern) => _catalog != null ? pattern.Resolve(_catalog) : _recipes[pattern];

    internal CatalogItem? Item(string id)
    {
        if (_catalog == null) return _items.GetValueOrDefault(id);
        _catalog.TryGetItem(id, out var item);
        return item;
    }

    internal IReadOnlyList<CatalogItem> Candidates(RecipeIngredient input)
    {
        if (!_matches.TryGetValue(input, out var matches))
            _matches[input] = matches = _catalog?.GetMatchingItems(input) ?? _ordered.Where(input.Matches).ToArray();
        return matches;
    }
}

// One set per completed job, including alternatives tried and discarded. An absent
// candidate becoming available can change the route just as losing a chosen one can.
internal sealed class OrderStockChecks
{
    private readonly HashSet<Recipe> _seen = new();
    private readonly Dictionary<string, List<RecipeIngredient>> _slots = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _exactCondition = new(StringComparer.OrdinalIgnoreCase);

    internal void Observe(Recipe recipe, OrderPlanningData data)
    {
        if (!_seen.Add(recipe)) return;
        foreach (var input in recipe.Inputs)
        {
            if (input.MatchesAny)
            {
                foreach (var item in data.Candidates(input)) Add(item.BrowseId, input, item);
            }
            else Add(input.BrowseId, input.ForRepair(recipe));
        }

        void Add(string id, RecipeIngredient input, CatalogItem? item = null)
        {
            if (!_slots.TryGetValue(id, out var slots)) _slots.Add(id, slots = new());
            slots.Add(input);
            // Wear can accumulate across slots; repairs also depend on the consumer's upper limit.
            if (input.RepairBelow.HasValue || input.IsPartialMaterial || input.GetConditionCost(item) > 0)
                _exactCondition.Add(id);
        }
    }

    internal bool Matches(CraftStock before, CraftStock after)
    {
        foreach (var pair in _slots)
        {
            string id = pair.Key;
            if (before.GetValueOrDefault(id) != after.GetValueOrDefault(id)) return false;
            before.Conditions.TryGetValue(id, out var oldCopies);
            after.Conditions.TryGetValue(id, out var newCopies);
            if (oldCopies == null || newCopies == null)
            {
                if (oldCopies != newCopies) return false;
                continue;
            }
            if (oldCopies.Count != newCopies.Count) return false;
            if (oldCopies.SequenceEqual(newCopies)) continue;
            // CraftConditions takes the lowest eligible copy first, not discovery order.
            var left = oldCopies.OrderBy(x => x).ToArray();
            var right = newCopies.OrderBy(x => x).ToArray();
            for (int i = 0; i < left.Length; i++)
            {
                if (left[i].Equals(right[i])) continue;
                if (_exactCondition.Contains(id) || (left[i] > 0) != (right[i] > 0)) return false;
                foreach (var slot in pair.Value)
                    if (slot.AcceptsCondition(left[i]) != slot.AcceptsCondition(right[i])) return false;
            }
        }
        return true;
    }
}
