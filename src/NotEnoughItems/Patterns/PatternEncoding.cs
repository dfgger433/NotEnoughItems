using System.Linq;

namespace NotEnoughItems;

internal enum PatternShortcut { Bookmark, Encode, Ignore }

internal static class PatternEncoding
{
    internal static PatternShortcut Shortcut(bool orderMode, bool control, bool shift, bool extraModifier)
    {
        if (!orderMode || !shift) return PatternShortcut.Bookmark;
        if (extraModifier) return PatternShortcut.Ignore;
        return control ? PatternShortcut.Bookmark : PatternShortcut.Encode;
    }

    // A hovered coproduct takes precedence over the row's selected output. An explicitly
    // pointed-at output with zero yield must not silently encode another product.
    internal static string? RowProduct(Recipe recipe, string? hovered, string? selected)
    {
        var target = recipe.Outputs.FirstOrDefault(o => RecipePattern.Same(o.BrowseId, hovered ?? string.Empty));
        target ??= recipe.Outputs.FirstOrDefault(o => RecipePattern.Same(o.BrowseId, selected ?? string.Empty));
        target ??= recipe.Outputs.FirstOrDefault(o => o.Amount > 0);
        return target is { Amount: > 0 } ? target.BrowseId : null;
    }

    internal static Recipe? Producer(Catalog catalog, string product, Recipe? favorite, Recipe? saved, out bool choose)
    {
        var producers = catalog.GetRecipesProducing(product)
            .Where(recipe => recipe.Outputs.Any(o => RecipePattern.Same(o.BrowseId, product) && o.Amount > 0)).ToArray();
        choose = false;
        if (favorite != null && producers.Contains(favorite)) return favorite;
        if (saved != null && producers.Contains(saved)) return saved;
        choose = producers.Length > 1;
        return choose ? null : producers.FirstOrDefault();
    }
}
