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
