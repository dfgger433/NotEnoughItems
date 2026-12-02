using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

internal enum CatalogSortMode { Source, Name, Category, Tags }

internal static class CatalogListing
{
    private static readonly IComparer<string?> NaturalOrder = Comparer<string?>.Create(CompareNames);

    internal static CatalogItem[] Sort(IEnumerable<CatalogItem> items, Func<string, string>? sourceName = null,
        CatalogSortMode mode = CatalogSortMode.Source)
    {
        var nonLiquids = new List<CatalogItem>();
        var liquids = new List<CatalogItem>();
        foreach (var item in items)
        {
            if (item.IsCatalogVisible)
                (item.IsLiquid ? liquids : nonLiquids).Add(item);
        }

        IEnumerable<CatalogItem> sortedNonLiquids = mode switch
        {
            CatalogSortMode.Name => nonLiquids.OrderBy(DisplayNameKey, NaturalOrder),
            CatalogSortMode.Category => nonLiquids.OrderBy(item => item.Kind)
                .ThenBy(item => item.CategoryId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(DisplayNameKey, NaturalOrder),
            CatalogSortMode.Tags => nonLiquids.OrderBy(PrimaryTagKey, NaturalOrder)
                .ThenBy(DisplayNameKey, NaturalOrder),
            _ => SortBySource(nonLiquids, sourceName)
        };
        return sortedNonLiquids.Concat(SortBySource(liquids, sourceName)).ToArray();
    }

    // Group by owner, not its display name, and preserve the input order within each group.
    private static IEnumerable<CatalogItem> SortBySource(IEnumerable<CatalogItem> items, Func<string, string>? sourceName) => items
        .GroupBy(item => item.Source, StringComparer.OrdinalIgnoreCase)
        .OrderBy(group => !group.Key.Equals("native", StringComparison.OrdinalIgnoreCase))
        .ThenBy(group => SortName(group.Key, sourceName), NaturalOrder)
        .SelectMany(group => group);

    internal static CatalogItem[] Filter(IEnumerable<CatalogItem> sortedItems, string query, PinyinSearch? pinyin,
        Func<string, string>? sourceName = null) => sortedItems
        .Where(item => NeiSearch.Matches(query, item.SearchText, item.Source,
            string.Join(" ", item.Tags), item.Description, item.Id, pinyin, sourceName))
        .ToArray();

    private static string SortName(string source, Func<string, string>? sourceName)
    {
        string? name = sourceName?.Invoke(source);
        return NeiSearch.CompactSource(string.IsNullOrWhiteSpace(name) ? source : name!).ToLowerInvariant();
    }

    private static string DisplayNameKey(CatalogItem item) => item.DisplayName.ToLowerInvariant();

    private static string? PrimaryTagKey(CatalogItem item)
    {
        string? primary = null;
        foreach (string tag in item.Tags)
        {
            string key = tag.ToLowerInvariant();
            if (NaturalOrder.Compare(key, primary) < 0)
                primary = key;
        }
        return primary;
    }

    private static int CompareNames(string? left, string? right)
    {
        // A missing tag belongs after all real tag groups.
        if (left == null) return right == null ? 0 : 1;
        if (right == null) return -1;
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
