using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

internal sealed class MissingMaterialSpawn(CatalogItem item, int amount, BookmarkItemData? data = null)
{
    internal CatalogItem Item { get; } = item;
    internal int Amount { get; } = amount;
    internal BookmarkItemData? Data { get; } = data;
}

internal static class MissingMaterialSpawnPolicy
{
    internal static string? BuildGroup(Catalog catalog, IEnumerable<(string Id, double Quantity)> entries,
        int maximum, Func<float>? getBottleCapacity, Func<string, object[], string> text, out List<MissingMaterialSpawn> batch) =>
        BuildSavedGroup(catalog, entries.Select(e => (e.Id, e.Quantity, (BookmarkItemData?)null)), maximum, getBottleCapacity, text, out batch);

    internal static string? BuildSavedGroup(Catalog catalog, IEnumerable<(string Id, double Quantity, BookmarkItemData? Data)> entries,
        int maximum, Func<float>? getBottleCapacity, Func<string, object[], string> text, out List<MissingMaterialSpawn> batch)
    {
        batch = new();
        var prepared = new List<MissingMaterialSpawn>();
        int remaining = maximum;
        float? bottleCapacity = null;
        foreach (var rows in entries.Where(entry => entry.Quantity != 0).GroupBy(entry => entry.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (rows.Key != null && (rows.Key.StartsWith("quality:", StringComparison.OrdinalIgnoreCase) ||
                rows.Key.StartsWith("tag:", StringComparison.OrdinalIgnoreCase)))
                return text("chain.spawn.choose_material", Array.Empty<object>());
            if (string.IsNullOrEmpty(rows.Key) || !catalog.TryGetItem(rows.Key, out var item) || item.IsVirtual ||
                item.Kind is not (CatalogItemKind.Item or CatalogItemKind.Liquid))
                return text("chain.spawn.unsupported_item", new object[] { rows.Key ?? string.Empty });

            foreach (var variant in rows.GroupBy(row => row.Data))
            {
                double units = variant.Sum(row => row.Quantity);
                if (item.IsLiquid)
                {
                    if (getBottleCapacity == null) return text("bookmark.spawn.together_liquid", Array.Empty<object>());
                    float capacity = bottleCapacity ??= getBottleCapacity();
                    if (!float.IsFinite(capacity) || capacity <= 0f)
                        return text("actions.error.temporary_bottle_unavailable", Array.Empty<object>());
                    units /= capacity;
                }
                double amount = Math.Ceiling(units);
                if (!(amount >= 1 && amount <= remaining)) return text("bookmark.spawn.limit", new object[] { maximum });
                prepared.Add(new MissingMaterialSpawn(item, (int)amount, variant.Key));
                remaining -= (int)amount;
            }
        }
        if (prepared.Count == 0) return text("bookmark.spawn.empty", Array.Empty<object>());
        batch = prepared;
        return null;
    }

    // A null capacity provider means this session cannot deliver filled bottles.
    internal static string? Build(Catalog catalog, BookmarkChainBalanceResult plan, Func<float>? getBottleCapacity,
        Func<string, object[], string> text, out List<MissingMaterialSpawn> batch)
    {
        batch = new();
        // Consumables are already net of upstream outputs. Retained tools also list
        // copies produced inside the chain; only external copies should be given.
        var inputs = plan.Inputs.Where(row => row.Quantity > row.PlannedSupply).ToArray();
        if (inputs.Any(row => row.IsRequirement)) return text("chain.spawn.choose_material", Array.Empty<object>());
        if (plan.Diagnostics.Any(issue => issue.Code != BookmarkChainDiagnosticCode.MissingMaterial))
            return text("chain.spawn.invalid_plan", Array.Empty<object>());
        if (inputs.Length == 0) return text("chain.spawn.nothing_missing", Array.Empty<object>());
        if (getBottleCapacity == null && inputs.Any(row => row.IsLiquid))
            return text("chain.spawn.together_liquid", Array.Empty<object>());

        var prepared = new List<MissingMaterialSpawn>();
        float? bottleCapacity = null;
        foreach (var rows in inputs.GroupBy(row => row.ItemId, StringComparer.OrdinalIgnoreCase))
        {
            bool liquid = rows.First().IsLiquid;
            var kind = liquid ? CatalogItemKind.Liquid : CatalogItemKind.Item;
            if (!catalog.TryGetItem(rows.Key, out var item) || item.Kind != kind || item.IsVirtual || rows.Any(row => row.IsLiquid != liquid))
                return text("chain.spawn.unsupported_item", new object[] { rows.Key ?? string.Empty });

            // The summary retains only the first ingredient for each ID. Check each
            // external slot so a later damaged-only slot cannot be masked by the first.
            if (plan.Steps.SelectMany(step => step.Inputs).Any(input =>
                string.Equals(input.ItemId, rows.Key, StringComparison.OrdinalIgnoreCase) &&
                input.Quantity - input.PlannedSupply > 1e-7 && input.Ingredient is { } ingredient &&
                (!ingredient.Matches(item) || (!liquid && !ingredient.AcceptsCondition(1f)))))
                return text("chain.spawn.unsupported_item", new object[] { item.DisplayName });

            double units = rows.Sum(row => row.Quantity - row.PlannedSupply);
            if (liquid)
            {
                float capacity = bottleCapacity ??= getBottleCapacity!();
                if (!float.IsFinite(capacity) || capacity <= 0f)
                    return text("actions.error.temporary_bottle_unavailable", Array.Empty<object>());
                units /= capacity;
            }
            double amount = Math.Ceiling(units);
            if (!(amount >= 1 && amount <= int.MaxValue)) return text("chain.spawn.invalid_plan", Array.Empty<object>());
            prepared.Add(new MissingMaterialSpawn(item, (int)amount));
        }
        batch = prepared;
        return null;
    }
}
