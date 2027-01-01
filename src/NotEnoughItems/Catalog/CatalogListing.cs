using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

// Tags remains readable so existing configurations can migrate to Category.
// Rules is handled by NeiWindow because it needs the optional Inventory Rule Sorter profile.
internal enum CatalogSortMode { Source, Name, Category, Tags, Rules }

internal static class CatalogListing
{
    private static readonly IComparer<string> NaturalOrder = Comparer<string>.Create(CompareNames);

    // Only source determines group membership and order; the selected mode sorts members, not groups.
    internal static CatalogItem[] Sort(IEnumerable<CatalogItem> items, Func<string, string>? sourceName = null,
        CatalogSortMode mode = CatalogSortMode.Source) => items
        .Where(item => item.IsCatalogVisible)
        .GroupBy(item => item.Source, StringComparer.OrdinalIgnoreCase)
        .OrderBy(group => !group.Key.Equals("native", StringComparison.OrdinalIgnoreCase))
        .ThenBy(group => SortName(group.Key, sourceName), NaturalOrder)
        .SelectMany(group => SortWithinSource(group, mode))
        .ToArray();

    private static IEnumerable<CatalogItem> SortWithinSource(IEnumerable<CatalogItem> group, CatalogSortMode mode) => mode switch
    {
        CatalogSortMode.Name => group.OrderBy(DisplayNameKey, NaturalOrder),
        CatalogSortMode.Category or CatalogSortMode.Tags => group.OrderBy(item => item.Kind)
            .ThenBy(item => item.CategoryId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(DisplayNameKey, NaturalOrder),
        _ => group
    };

    // The rule sorter orders the whole catalog by the player's profile. NEI still presents every mod
    // as one contiguous group and places a group's liquids after its items, so the provider order is
    // rebuilt around those groups. A group keeps the provider order of its members: its position is
    // the first appearance of one of them, and only the liquids move behind that group's items.
    internal static CatalogItem[] ApplyRuleFallback(IEnumerable<CatalogItem> ordered)
    {
        var sources = new List<string>();
        var items = new Dictionary<string, List<CatalogItem>>(StringComparer.OrdinalIgnoreCase);
        var liquids = new Dictionary<string, List<CatalogItem>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in ordered)
        {
            if (!item.IsCatalogVisible) continue;
            if (!items.TryGetValue(item.Source, out var members))
            {
                sources.Add(item.Source);
                items.Add(item.Source, members = new List<CatalogItem>());
                liquids.Add(item.Source, new List<CatalogItem>());
            }
            (item.IsLiquid ? liquids[item.Source] : members).Add(item);
        }

        var result = new List<CatalogItem>();
        foreach (string source in sources)
        {
            result.AddRange(items[source]);
            result.AddRange(liquids[source]);
        }
        return result.ToArray();
    }

    internal static CatalogItem[] Filter(IEnumerable<CatalogItem> sortedItems, string query, PinyinSearch? pinyin,
        Func<string, string>? sourceName = null, Func<CatalogItem, string>? readDescription = null) =>
        FilterWithRules(sortedItems, query, pinyin, sourceName, readDescription, null);

    internal static CatalogItem[] FilterWithRules(IEnumerable<CatalogItem> sortedItems, string query, PinyinSearch? pinyin,
        Func<string, string>? sourceName, Func<CatalogItem, string>? readDescription, Func<CatalogItem, bool, bool>? rules) =>
        sortedItems.Where(item =>
        {
            bool match = NeiSearch.Matches(query, item.SearchText, item.Source, item.CategoryId, item.Description,
                item.SearchIds, pinyin, sourceName, readDescription == null ? null : () => readDescription(item));
            return rules?.Invoke(item, match) ?? match;
        }).ToArray();

    private static string SortName(string source, Func<string, string>? sourceName)
    {
        string? name = sourceName?.Invoke(source);
        return NeiSearch.CompactSource(string.IsNullOrWhiteSpace(name) ? source : name!).ToLowerInvariant();
    }

    private static string DisplayNameKey(CatalogItem item) => item.DisplayName.ToLowerInvariant();

    private static int CompareNames(string left, string right)
    {
        int leftIndex = 0, rightIndex = 0;
        while (leftIndex < left.Length && rightIndex < right.Length)
        {
            if (IsDigit(left[leftIndex]) && IsDigit(right[rightIndex]))
            {
                int leftEnd = leftIndex;
                while (leftEnd < left.Length && IsDigit(left[leftEnd])) leftEnd++;
                int rightEnd = rightIndex;
                while (rightEnd < right.Length && IsDigit(right[rightEnd])) rightEnd++;

                int leftSignificant = leftIndex;
                while (leftSignificant < leftEnd && left[leftSignificant] == '0') leftSignificant++;
                int rightSignificant = rightIndex;
                while (rightSignificant < rightEnd && right[rightSignificant] == '0') rightSignificant++;
                int comparison = (leftEnd - leftSignificant).CompareTo(rightEnd - rightSignificant);
                if (comparison != 0) return comparison;
                for (int offset = 0; offset < leftEnd - leftSignificant; offset++)
                {
                    comparison = left[leftSignificant + offset].CompareTo(right[rightSignificant + offset]);
                    if (comparison != 0) return comparison;
                }
                leftIndex = leftEnd;
                rightIndex = rightEnd;
                continue;
            }

            int characterComparison = CharacterRank(left[leftIndex]).CompareTo(CharacterRank(right[rightIndex]));
            if (characterComparison != 0) return characterComparison;
            leftIndex++;
            rightIndex++;
        }
        return (leftIndex == left.Length, rightIndex == right.Length) switch
        {
            (true, true) => 0,
            (true, false) => -1,
            _ => 1
        };
    }

    private static bool IsDigit(char c) => c >= '0' && c <= '9';

    private static int CharacterRank(char c) => c switch
    {
        >= 'a' and <= 'z' => c - 'a',
        >= '0' and <= '9' => 26 + c - '0',
        _ => 36 + c
    };
}
