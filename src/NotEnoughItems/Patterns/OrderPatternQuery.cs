using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx.Logging;

namespace NotEnoughItems;

internal enum OrderPatternSort { Name, StoredAmount, Rules }
internal enum OrderPatternView { Terminal, Management }

internal static class OrderPatternSorting
{
    internal static OrderPatternSort Next(OrderPatternSort sort, bool rulesAvailable) => sort switch
    {
        OrderPatternSort.Name => OrderPatternSort.StoredAmount,
        OrderPatternSort.StoredAmount when rulesAvailable => OrderPatternSort.Rules,
        _ => OrderPatternSort.Name,
    };
}

/// <summary>One encoded pattern, including its carried output amount even when the recipe no longer resolves.</summary>
internal sealed class OrderPatternRow
{
    internal RecipePattern Pattern { get; }
    internal string OutputId => Pattern.OutputId;
    internal string DisplayName { get; }
    internal bool IsLiquid => OutputId.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase);
    internal Recipe? Recipe { get; }
    internal double StoredAmount { get; }
    internal bool IsCraftable => Recipe != null;

    private readonly CatalogItem? _item;
    private readonly string _text, _source;

    internal OrderPatternRow(RecipePattern pattern, double storedAmount, Catalog catalog, Func<string, string>? sourceName)
    {
        Pattern = pattern;
        Recipe = pattern.Resolve(catalog);
        StoredAmount = storedAmount;
        catalog.TryGetItem(OutputId, out var item);
        DisplayName = item?.DisplayName ?? Recipe?.Outputs.FirstOrDefault(output => output.Amount > 0 &&
            RecipePattern.Same(output.BrowseId, OutputId) && output.DisplayName.Length > 0)?.DisplayName ?? OutputId;
        _item = item;
        _source = pattern.Source;
        _text = string.Join("\n", DisplayName, OutputId, Recipe?.Name, pattern.RecipeId, _source,
            _source.Length == 0 ? string.Empty : sourceName?.Invoke(_source));
    }

    internal bool CanSupplyTool(RecipeIngredient tool)
    {
        if (Recipe == null) return false;
        bool matches = tool.MatchesAny ? _item != null && tool.Matches(_item) : RecipePattern.Same(tool.BrowseId, OutputId);

        // Only the encoded output counts, not other products of the same recipe.
        return matches && Recipe.Outputs.Any(output => output.Amount > 0 && RecipePattern.Same(output.BrowseId, OutputId) &&
            output.IsLiquid == tool.IsLiquid && (output.IsLiquid ||
                output.Condition >= tool.MinimumCondition && (!tool.NoMaxCondition || output.Condition < .991f)));
    }

    internal bool Matches(string query, PinyinSearch? pinyin, Func<string, string>? sourceName, Func<CatalogItem, string>? readDescription) =>
        NeiSearch.Matches(query, _text, _source, _item?.CategoryId ?? string.Empty, _item?.Description ?? string.Empty,
            OutputId, pinyin, sourceName, _item == null || readDescription == null ? null : () => readDescription(_item));
}

/// <summary>Lists only encoded patterns. Carried stock annotates those rows without adding any.</summary>
internal sealed class OrderPatternQuery
{
    private Catalog? _catalog;
    private int _revision;
    private IReadOnlyList<RecipePattern>? _patterns;
    private IReadOnlyDictionary<string, double>? _stock;
    private Func<string, string>? _sourceName;
    private OrderPatternRow[] _byName = Array.Empty<OrderPatternRow>();
    private readonly HashSet<string> _terminalOutputs = new(StringComparer.OrdinalIgnoreCase);

    private static readonly ManualLogSource RuleSortLog = Logger.CreateLogSource("NotEnoughItems.OrderSort");
    private RuleSort? _ruleSort;
    private object? _ruleProfile;
    private IReadOnlyList<CatalogItem>? _ruleItems;
    private OrderPatternRow[]? _byRules;
    private int _rankedCount;

    private string? _query;
    private PinyinSearch? _pinyin;
    private Func<CatalogItem, string>? _readDescription;
    private OrderPatternSort _sort;
    private OrderPatternView _view;
    private bool _descending;
    private IReadOnlyList<OrderPatternRow> _result = Array.Empty<OrderPatternRow>();

    internal int TotalCount => _view == OrderPatternView.Terminal ? _terminalOutputs.Count : _byName.Length;
    internal bool HasSavedPatterns => _byName.Length != 0;
    internal void InvalidateResults() => _query = null;

    // The stock reference is a published snapshot. Querying never walks the player's inventory.
    internal IReadOnlyList<OrderPatternRow> GetRows(Catalog catalog, IReadOnlyList<RecipePattern> patterns,
        IReadOnlyDictionary<string, double> stock, string? query, OrderPatternSort sort = OrderPatternSort.Name,
        bool descending = false, PinyinSearch? pinyin = null, Func<string, string>? sourceName = null,
        Func<CatalogItem, string>? readDescription = null, RuleSort? ruleSort = null,
        IReadOnlyList<CatalogItem>? ruleItems = null, OrderPatternView view = OrderPatternView.Terminal)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        if (patterns == null) throw new ArgumentNullException(nameof(patterns));
        if (stock == null) throw new ArgumentNullException(nameof(stock));
        int revision = catalog.Revision;
        bool patternsChanged = !ReferenceEquals(catalog, _catalog) || revision != _revision || !ReferenceEquals(patterns, _patterns);
        if (patternsChanged || !ReferenceEquals(stock, _stock) || sourceName != _sourceName)
        {
            var entries = new Dictionary<string, (RecipePattern Pattern, double Stored)>(StringComparer.OrdinalIgnoreCase);
            foreach (var pattern in patterns) entries.TryAdd(pattern.OutputId, (pattern, 0));
            foreach (var pair in stock)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || !(pair.Value > 0) || double.IsInfinity(pair.Value) ||
                    !entries.TryGetValue(pair.Key, out var entry)) continue;
                entries[pair.Key] = (entry.Pattern, entry.Stored + pair.Value);
            }

            _byName = entries.Values.Select(entry => new OrderPatternRow(entry.Pattern, entry.Stored, catalog, sourceName))
                .OrderBy(row => row.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.OutputId, StringComparer.Ordinal).ToArray();
            if (patternsChanged) RebuildTerminalOutputs();
            _patterns = patterns;
            _stock = stock;
            _catalog = catalog;
            _revision = revision;
            _sourceName = sourceName;
            _byRules = null;
            _query = null;
        }

        if (sort == OrderPatternSort.Rules)
        {
            var profile = ruleSort?.CurrentProfile;
            if (!ReferenceEquals(_ruleSort, ruleSort) || !ReferenceEquals(_ruleProfile, profile) ||
                !ReferenceEquals(_ruleItems, ruleItems))
            {
                _ruleSort = ruleSort;
                _ruleProfile = profile;
                _ruleItems = ruleItems;
                _byRules = null;
                _query = null;
            }
        }

        query ??= string.Empty;
        if (_query == query && _sort == sort && _view == view && _descending == descending && ReferenceEquals(_pinyin, pinyin) &&
            _readDescription == readDescription) return _result;
        string expression = ToNeiQuery(query);
        IEnumerable<OrderPatternRow> rows = _byName;
        if (sort == OrderPatternSort.Rules)
        {
            _byRules ??= SortByRules(sourceName);
            rows = descending ? _byRules.Take(_rankedCount).Reverse().Concat(_byRules.Skip(_rankedCount)) : _byRules;
        }
        if (view == OrderPatternView.Terminal) rows = rows.Where(row => _terminalOutputs.Contains(row.OutputId));
        if (expression.Length > 0) rows = rows.Where(row => row.Matches(expression, pinyin, sourceName, readDescription));
        if (sort == OrderPatternSort.StoredAmount)
            // Zero is an actual stock count. Stable sorting keeps the name/ID order for ties.
            rows = descending ? rows.OrderByDescending(row => row.StoredAmount) : rows.OrderBy(row => row.StoredAmount);
        else if (sort == OrderPatternSort.Name && descending) rows = rows.Reverse();

        _result = Array.AsReadOnly(rows.ToArray());
        _query = query;
        _sort = sort;
        _view = view;
        _descending = descending;
        _pinyin = pinyin;
        _readDescription = readDescription;
        return _result;
    }

    private void RebuildTerminalOutputs()
    {
        // Inspect every resolved pattern before filtering: a hidden tool may itself require another tool.
        var tools = (from row in _byName
                     from input in row.Recipe?.Inputs ?? Array.Empty<RecipeIngredient>()
                     where input.IsCatalyst
                     select (Consumer: row, Input: input)).ToArray();
        _terminalOutputs.Clear();
        foreach (var row in _byName)
            if (row.IsCraftable && !tools.Any(tool => tool.Consumer != row && row.CanSupplyTool(tool.Input)))
                _terminalOutputs.Add(row.OutputId);
    }

    private OrderPatternRow[] SortByRules(Func<string, string>? sourceName)
    {
        // Keep outputs without catalog metadata visible, in name order after the ranked outputs.
        _rankedCount = _byName.Length;
        if (_ruleSort == null || _ruleProfile == null || _ruleItems == null || _byName.Length == 0) return _byName;
        try
        {
            var rowsById = _byName.ToDictionary(row => row.OutputId, StringComparer.OrdinalIgnoreCase);
            var items = _ruleItems.Where(item => rowsById.ContainsKey(item.BrowseId));
            var result = _ruleSort.Sort(items, _ruleProfile, sourceName)
                .Select(item => rowsById[item.BrowseId]).ToList();
            var ranked = new HashSet<OrderPatternRow>(result);
            if (ranked.Count != result.Count) throw new InvalidOperationException("The rule order repeated a pattern output.");
            result.AddRange(_byName.Where(row => !ranked.Contains(row)));
            _rankedCount = ranked.Count;
            return result.ToArray();
        }
        catch (Exception error)
        {
            RuleSortLog.LogWarning("Could not apply the Inventory Rule Sorter profile to order patterns; using name order. " +
                error.GetBaseException().Message);
            return _byName;
        }
    }

    // Preserve the terminal's *ID spelling at the start of a term. Leave quoted phrases, exclusions and OR to NEI.
    private static string ToNeiQuery(string query)
    {
        if (query.All(c => c == '|' || char.IsWhiteSpace(c))) return string.Empty;
        if (query.IndexOf('*') < 0) return query;
        var result = new StringBuilder(query.Length);
        bool quoted = false;
        for (int i = 0; i < query.Length; i++)
        {
            char c = query[i];
            if (!quoted && c == '*' && (StartsTerm(i) || (i > 0 && query[i - 1] == '-' && StartsTerm(i - 1))))
            {
                result.Append('&');
                // A bare * matches every type ID. Every encoded output has a type prefix and a colon.
                if (i + 1 == query.Length || IsSeparator(query[i + 1])) result.Append(':');
                continue;
            }
            if (c == '"') quoted = !quoted;
            result.Append(c);
        }
        return result.ToString();

        bool StartsTerm(int position) => position == 0 || IsSeparator(query[position - 1]);
        static bool IsSeparator(char c) => c == '|' || char.IsWhiteSpace(c);
    }
}
