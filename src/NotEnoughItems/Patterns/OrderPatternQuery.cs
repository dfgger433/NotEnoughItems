using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace NotEnoughItems;

internal enum OrderPatternSort { Name, BatchYield }

/// <summary>Display and search data for the exact encoded output in a catalog snapshot.</summary>
internal sealed class OrderPatternRow
{
    internal RecipePattern Pattern { get; }
    internal string OutputId => Pattern.OutputId;
    internal string DisplayName { get; }
    internal bool IsLiquid => OutputId.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase);
    internal Recipe? Recipe { get; }
    internal long? BatchYield { get; }

    private readonly string _text, _tags, _description;

    internal OrderPatternRow(RecipePattern pattern, Catalog catalog, Func<string, string>? sourceName)
    {
        Pattern = pattern;
        Recipe = pattern.Resolve(catalog);
        catalog.TryGetItem(OutputId, out var item);
        string? outputName = null;
        if (Recipe != null)
        {
            long total = 0;
            foreach (var output in Recipe.Outputs)
            {
                if (output.Amount <= 0 || !RecipePattern.Same(output.BrowseId, OutputId)) continue;
                total += output.Amount;
                if (outputName == null && output.DisplayName.Length > 0) outputName = output.DisplayName;
            }
            BatchYield = total;
        }
        DisplayName = item?.DisplayName ?? outputName ?? OutputId;
        _tags = item == null ? string.Empty : string.Join(" ", item.Tags);
        _description = item?.Description ?? string.Empty;
        // An encoded recipe and its owner are the location/context for a pattern, like a parent bag for an inventory row.
        _text = string.Join("\n", DisplayName, OutputId, Recipe?.Name ?? string.Empty, Pattern.RecipeId,
            Pattern.Source, sourceName?.Invoke(Pattern.Source) ?? string.Empty);
    }

    internal bool Matches(string query, PinyinSearch? pinyin, Func<string, string>? sourceName) =>
        NeiSearch.Matches(query, _text, Pattern.Source, _tags, _description, OutputId, pinyin, sourceName);
}

/// <summary>Projects encoded patterns into read-only rows shared by the terminal's IMGUI events.</summary>
internal sealed class OrderPatternQuery
{
    private Catalog? _catalog;
    private int _revision;
    private IReadOnlyList<RecipePattern>? _patterns;
    private Func<string, string>? _sourceName;
    private OrderPatternRow[] _byName = Array.Empty<OrderPatternRow>();

    private string? _query;
    private PinyinSearch? _pinyin;
    private OrderPatternSort _sort;
    private bool _descending;
    private IReadOnlyList<OrderPatternRow> _result = Array.Empty<OrderPatternRow>();

    // The library publishes a new list on save, delete or reload. Catalog revisions include language/provider changes.
    internal IReadOnlyList<OrderPatternRow> GetRows(Catalog catalog, IReadOnlyList<RecipePattern> patterns, string? query,
        OrderPatternSort sort = OrderPatternSort.Name, bool descending = false, PinyinSearch? pinyin = null,
        Func<string, string>? sourceName = null)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        if (patterns == null) throw new ArgumentNullException(nameof(patterns));
        int revision = catalog.Revision;
        if (!ReferenceEquals(catalog, _catalog) || revision != _revision || !ReferenceEquals(patterns, _patterns) || sourceName != _sourceName)
        {
            _byName = patterns.Select(p => new OrderPatternRow(p, catalog, sourceName))
                .OrderBy(row => row.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.OutputId, StringComparer.Ordinal).ToArray();
            _patterns = patterns;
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
        if (sort == OrderPatternSort.BatchYield)
        {
            // Unknown yields go last in either direction. LINQ's stable sort retains name/ID order within ties.
            var knownFirst = rows.OrderBy(row => !row.BatchYield.HasValue);
            rows = descending ? knownFirst.ThenByDescending(row => row.BatchYield) : knownFirst.ThenBy(row => row.BatchYield);
        }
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
