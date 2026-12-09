using System;
using System.Globalization;
using System.Linq;

namespace NotEnoughItems;

/// <summary>Projects an order's external shortages into bookmarks. Never reads or mutates game inventory.</summary>
internal static class OrderShortageBookmarks
{
    internal static ShortageSyncResult Sync(BookmarkBook book, string preferredPage, string outputId, int quantity,
        BookmarkChainBalanceResult plan) => book.SyncOrderShortages(preferredPage, outputId, quantity,
            // ExternalShortages is the single planner-owned source. It excludes missing root products and
            // planned intermediate output that is blocked downstream, while retaining unresolved requirements.
            plan.ExternalShortages.Select(ToRow));

    private static ShortageRow ToRow(BookmarkChainBalanceAmount row)
    {
        var ingredient = row.SharedRequirement ?? row.Ingredient;
        string requirementKey = row.IsRequirement ? ingredient?.BrowseId ?? row.ItemId : row.ItemId;
        string condition = row.IsRequirement ? RequirementCondition(ingredient, row.ItemId) : string.Empty;
        double amount = ingredient?.Amount ?? row.Quantity;
        return new ShortageRow(row.ItemId, row.Quantity, row.IsLiquid, row.IsRequirement,
            row.IsRequirement ? requirementKey : null, amount, row.IsRequirement ? condition : null);
    }

    private static string RequirementCondition(RecipeIngredient? ingredient, string fallback)
    {
        if (ingredient == null) return fallback;
        return string.Join("|", ingredient.QualityId, ingredient.RequiredTag,
            ingredient.MinimumCondition.ToString("R", CultureInfo.InvariantCulture),
            ingredient.NoMaxCondition ? "1" : "0", ingredient.IgnoredItemId, ingredient.IsCatalyst ? "1" : "0");
    }

    internal static RecipeIngredient? ToIngredient(BookmarkBook.Entry entry)
    {
        if (!entry.IsRequirement) return null;
        string quality = string.Empty, tag = string.Empty, ignored = string.Empty;
        float minCondition = 0f;
        bool noMax = false, catalyst = false;
        if (!string.IsNullOrEmpty(entry.RequirementCondition))
        {
            string[] parts = entry.RequirementCondition!.Split('|');
            if (parts.Length >= 6)
            {
                quality = parts[0];
                tag = parts[1];
                float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out minCondition);
                noMax = parts[3] == "1";
                ignored = parts[4];
                catalyst = parts[5] == "1";
            }
        }
        if (quality.Length == 0 && tag.Length == 0)
        {
            string key = entry.RequirementKey ?? entry.Id;
            if (key.StartsWith("tag:", StringComparison.OrdinalIgnoreCase))
                tag = key.Substring(4);
            else if (key.StartsWith("quality:", StringComparison.OrdinalIgnoreCase))
            {
                string rest = key.Substring(8);
                int colon = rest.IndexOf(':');
                quality = colon >= 0 ? rest.Substring(0, colon) : rest;
            }
        }
        float amount = (float)(entry.RequirementAmount > 0 ? entry.RequirementAmount : entry.Quantity);
        return new RecipeIngredient("", amount, isLiquid: entry.RequirementIsLiquid, isCatalyst: catalyst,
            matchesAny: true, qualityId: quality, minimumCondition: minCondition, ignoredItemId: ignored, requiredTag: tag)
        {
            NoMaxCondition = noMax
        };
    }
}

