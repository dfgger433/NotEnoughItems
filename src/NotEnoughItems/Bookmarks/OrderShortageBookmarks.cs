using System.Linq;

namespace NotEnoughItems;

/// <summary>Projects an order's already-allocated shortages into bookmarks. Never reads or mutates game inventory.</summary>
internal static class OrderShortageBookmarks
{
    internal static ShortageSyncResult Sync(BookmarkBook book, string preferredPage, string outputId, int quantity,
        BookmarkChainBalanceResult plan) => book.SyncOrderShortages(preferredPage, outputId, quantity,
            // A missing root pattern also reports an unmet *output*, not a missing ingredient. Diagnostics alone
            // (e.g. a cycle) never stand for a material, but an actual short, concrete seed slot still counts.
            plan.Missing.Where(row => row.Ingredient != null)
                .Select(row => (row.ItemId, row.Quantity, row.IsLiquid, row.IsRequirement)));
}
