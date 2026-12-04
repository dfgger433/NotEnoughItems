using System;
using UnityEngine;

namespace NotEnoughItems;

// Screen-space targets for the recipe buttons, clipped to the visible part of the scroll view.
internal readonly struct RecipeActionHits(RecipeGridLayout grid, Rect viewport, Vector2 offset, bool hasOutputs)
{
    internal readonly Rect Favorite = hasOutputs ? RecipeListLayout.VisibleHit(grid.Favorite, viewport, offset) : default;
    internal readonly Rect Plus = RecipeListLayout.VisibleHit(grid.Transfer, viewport, offset);

    // Ordering needs a product, but does not require the native crafting menu.
    internal bool CanOrderAt(Vector2 pointer) => hasOutputs && Plus.Contains(pointer);
}

// Translate a scroll-content hit target to the visible GUI coordinates.
internal static class RecipeListLayout
{
    internal static Rect VisibleHit(Rect local, Rect viewport, Vector2 offset)
    {
        local.position += offset;
        float left = Math.Max(local.xMin, viewport.xMin), top = Math.Max(local.yMin, viewport.yMin);
        float right = Math.Min(local.xMax, viewport.xMax), bottom = Math.Min(local.yMax, viewport.yMax);
        return left < right && top < bottom ? Rect.MinMaxRect(left, top, right, bottom) : default;
    }
}
