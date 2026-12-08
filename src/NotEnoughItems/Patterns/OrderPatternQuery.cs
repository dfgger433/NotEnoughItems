using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace NotEnoughItems;

internal enum OrderPatternSort { Name, StoredAmount }

/// <summary>One typed output in the union of stored items and saved patterns.</summary>
internal sealed class OrderPatternRow
{
    internal RecipePattern? Pattern { get; }
    internal string OutputId { get; }
    internal string DisplayName { get; }
    internal bool IsLiquid => OutputId.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase);
    internal Recipe? Recipe { get; }
    internal double StoredAmount { get; }
    internal bool IsCraftable => Pattern != null && Recipe != null;

    private readonly string _text, _source, _tags, _description;

    internal OrderPatternRow(string outputId, RecipePattern? pattern, double storedAmount, Catalog catalog,
        Func<string, string>? sourceName)
    {
        OutputId = outputId;
        Pattern = pattern;
        Recipe = pattern?.Resolve(catalog);
        StoredAmount = storedAmount;
        catalog.TryGetItem(outputId, out var item);
        DisplayName = item?.DisplayName ?? Recipe?.Outputs.FirstOrDefault(output => output.Amount > 0 &&
            RecipePattern.Same(output.BrowseId, outputId) && output.DisplayName.Length > 0)?.DisplayName ?? outputId;
        _tags = item == null ? string.Empty : string.Join(" ", item.Tags);
        _description = item?.Description ?? string.Empty;
        _source = pattern?.Source ?? item?.Source ?? string.Empty;
        _text = string.Join("\n", DisplayName, outputId, Recipe?.Name, pattern?.RecipeId, _source,
            _source.Length == 0 ? string.Empty : sourceName?.Invoke(_source));
    }

    internal bool Matches(string query, PinyinSearch? pinyin, Func<string, string>? sourceName) =>
        NeiSearch.Matches(query, _text, _source, _tags, _description, OutputId, pinyin, sourceName);
}

/// <summary>Projects encoded patterns and player stock into read-only terminal rows.</summary>
internal sealed class OrderPatternQuery
{
    private Catalog? _catalog;
    private int _revision;
    private IReadOnlyList<RecipePattern>? _patterns;
    private IReadOnlyDictionary<string, double>? _stock;
    private Func<string, string>? _sourceName;
    private OrderPatternRow[] _byName = Array.Empty<OrderPatternRow>();

    private string? _query;
    private PinyinSearch? _pinyin;
    private OrderPatternSort _sort;
    private bool _descending;
    private IReadOnlyList<OrderPatternRow> _result = Array.Empty<OrderPatternRow>();

    internal int TotalCount => _byName.Length;

    // The stock reference is a published snapshot. Querying never walks the player's inventory.
    internal IReadOnlyList<OrderPatternRow> GetRows(Catalog catalog, IReadOnlyList<RecipePattern> patterns,
        IReadOnlyDictionary<string, double> stock, string? query, OrderPatternSort sort = OrderPatternSort.Name,
        bool descending = false, PinyinSearch? pinyin = null, Func<string, string>? sourceName = null)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        if (patterns == null) throw new ArgumentNullException(nameof(patterns));
        if (stock == null) throw new ArgumentNullException(nameof(stock));
        int revision = catalog.Revision;
        if (!ReferenceEquals(catalog, _catalog) || revision != _revision || !ReferenceEquals(patterns, _patterns) ||
            !ReferenceEquals(stock, _stock) || sourceName != _sourceName)
        {
            var entries = new Dictionary<string, (RecipePattern? Pattern, double Stored)>(StringComparer.OrdinalIgnoreCase);
            foreach (var pattern in patterns) entries.TryAdd(pattern.OutputId, (pattern, 0));
            foreach (var pair in stock)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || !(pair.Value > 0) || double.IsInfinity(pair.Value)) continue;
                entries.TryGetValue(pair.Key, out var entry);
                entries[pair.Key] = (entry.Pattern, entry.Stored + pair.Value);
            }

            _byName = entries.Select(pair => new OrderPatternRow(pair.Key, pair.Value.Pattern, pair.Value.Stored, catalog, sourceName))
                .OrderBy(row => row.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.OutputId, StringComparer.Ordinal).ToArray();
            _patterns = patterns;
            _stock = stock;
            _catalog = catalog;
            _revision = revision;
            _sourceName = sourceName;
            _query = null;
        }

        query ??= string.Empty;
        if (_query == query && _sort == sort && _descending == descending && ReferenceEquals(_pinyin, pinyin)) return _result;
        string expression = ToNeiQuery(query);
        IEnumerable<OrderPatternRow> rows = _byName;
        if (expression.Length > 0) rows = rows.Where(row => row.Matches(expression, pinyin, sourceName));
        if (sort == OrderPatternSort.StoredAmount)
            // Zero is an actual stock count. Stable sorting keeps the name/ID order for ties.
            rows = descending ? rows.OrderByDescending(row => row.StoredAmount) : rows.OrderBy(row => row.StoredAmount);
        else if (descending) rows = rows.Reverse();

        _result = Array.AsReadOnly(rows.ToArray());
        _query = query;
        _sort = sort;
        _descending = descending;
        _pinyin = pinyin;
        return _result;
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
