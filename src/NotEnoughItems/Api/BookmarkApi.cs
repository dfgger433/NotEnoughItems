using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace NotEnoughItems;

/// <summary>A detached, read-only view of the player's bookmarks, including unresolved rows.</summary>
public sealed class BookmarkSnapshot
{
    internal BookmarkSnapshot(BookmarkBook book, object token, string active, string[] pages, bool blocked)
    {
        ActivePage = active;
        SavingBlocked = blocked;
        Pages = Array.AsReadOnly(pages);
        Entries = Array.AsReadOnly(book.Entries.Select((entry, index) => new BookmarkEntry(entry, token, index)).ToArray());
        var groups = book.Entries.ToLookup(entry => entry.Page, entry => entry.Group);
        Groups = Array.AsReadOnly(pages.SelectMany(page => groups[page].Prepend("").Distinct(StringComparer.Ordinal)
            .Select(group => new BookmarkGroup(book, page, group))).ToArray());
        FavoriteMaterials = Array.AsReadOnly(book.FavoriteMaterials.ToArray());
        FavoriteRoutes = new ReadOnlyDictionary<string, string>(book.FavoriteRoutes.ToDictionary(
            pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase));
        LegacyFavoriteRecipes = Array.AsReadOnly(book.Favorites.ToArray());
    }

    /// <summary>Currently selected page, even while the panel is hidden.</summary>
    public string ActivePage { get; }
    /// <summary>True if storage has blocked writes, for example after an unreadable save.</summary>
    public bool SavingBlocked { get; }
    /// <summary>Case-sensitive page names in navigation order, including the implicit default page.</summary>
    public IReadOnlyList<string> Pages { get; }
    /// <summary>Saved rows. Filter by page to obtain that page's order, including collapsed members.</summary>
    public IReadOnlyList<BookmarkEntry> Entries { get; }
    /// <summary>Display settings for every page's ungrouped lane and each named group.</summary>
    public IReadOnlyList<BookmarkGroup> Groups { get; }
    /// <summary>Explicit material preferences, independent of preferred recipes.</summary>
    public IReadOnlyList<string> FavoriteMaterials { get; }
    /// <summary>Saved product IDs mapped to full recipe keys, including temporarily missing routes.</summary>
    public IReadOnlyDictionary<string, string> FavoriteRoutes { get; }
    /// <summary>Older recipe-wide favorites that apply to outputs without a resolved explicit route.</summary>
    public IReadOnlyList<string> LegacyFavoriteRecipes { get; }
}

/// <summary>Display settings for one bookmark group or ungrouped lane.</summary>
public sealed class BookmarkGroup
{
    internal BookmarkGroup(BookmarkBook book, string page, string group)
    {
        Page = page;
        Group = group;
        Compact = book.IsCompact(page, group);
        Chain = book.IsChainEnabled(page, group);
        Collapsed = book.IsCollapsed(page, group);
    }

    /// <summary>Owning page name.</summary>
    public string Page { get; }
    /// <summary>Page-local group ID; empty for the ungrouped lane.</summary>
    public string Group { get; }
    /// <summary>Whether the group uses compact layout.</summary>
    public bool Compact { get; }
    /// <summary>Whether recipes in this group form a crafting chain.</summary>
    public bool Chain { get; }
    /// <summary>Whether the group is folded.</summary>
    public bool Collapsed { get; }
}

/// <summary>A single saved row. Obtain a fresh snapshot after each edit or view change before targeting a row again.</summary>
public sealed class BookmarkEntry
{
    internal BookmarkEntry(BookmarkBook.Entry row, object token, int index)
    {
        Token = token;
        Index = index;
        Page = row.Page;
        Group = row.Group;
        Id = row.Id;
        ItemId = row.ItemId;
        Quantity = row.Quantity;
        ShowQuantity = row.ShowQuantity;
        IsRecipe = row.IsRecipe;
        ShowIngredients = row.ShowRecipe;
        LegacyRecipeQuantity = row.LegacyRecipeQuantity;
        RecipeCollapsed = row.IsRecipeCollapsed;
        SupplyOnly = row.SupplyOnly;
        IsRequirement = row.IsRequirement;
        IsAutomaticShortage = row.ShortageOrder.HasValue;
        HasItemData = row.ItemData != null;
        Variants = new ReadOnlyDictionary<int, string>(new Dictionary<int, string>(row.VariantChoices));
        IngredientOrder = Array.AsReadOnly(row.IngredientOrder.ToArray());
    }

    internal object Token { get; }
    internal int Index { get; }
    /// <summary>Owning page name.</summary>
    public string Page { get; }
    /// <summary>Page-local group ID; empty when ungrouped.</summary>
    public string Group { get; }
    /// <summary>Stored ID, including the full recipe/source/id key for a recipe. Not unique among rows.</summary>
    public string Id { get; }
    /// <summary>Material ID or selected recipe output; null for requirements or recipes with no saved selection.</summary>
    public string? ItemId { get; }
    /// <summary>Saved amount in item units, mL or recipe batches, except legacy recipes stored in output units.</summary>
    public int Quantity { get; }
    /// <summary>Whether the saved quantity is displayed explicitly.</summary>
    public bool ShowQuantity { get; }
    /// <summary>Whether this row references a recipe.</summary>
    public bool IsRecipe { get; }
    /// <summary>Whether this recipe displays its ingredients.</summary>
    public bool ShowIngredients { get; }
    /// <summary>Whether the saved recipe quantity still uses legacy output units.</summary>
    public bool LegacyRecipeQuantity { get; }
    /// <summary>Whether this recipe's upstream chain is folded.</summary>
    public bool RecipeCollapsed { get; }
    /// <summary>Whether this recipe supplies a chain without requesting its own output.</summary>
    public bool SupplyOnly { get; }
    /// <summary>Whether this is a saved quality or tag requirement rather than a material.</summary>
    public bool IsRequirement { get; }
    /// <summary>Whether an order still owns and updates this shortage row.</summary>
    public bool IsAutomaticShortage { get; }
    /// <summary>Whether a saved item state is attached. Its private payload is not exposed.</summary>
    public bool HasItemData { get; }
    /// <summary>Saved material choices by zero-based ingredient slot.</summary>
    public IReadOnlyDictionary<int, string> Variants { get; }
    /// <summary>Saved ingredient display order by zero-based slot.</summary>
    public IReadOnlyList<int> IngredientOrder { get; }
}

/// <summary>Reads and edits persistent player bookmarks on the Unity main thread. Edits are not source registrations.</summary>
/// <remarks>Each successful edit saves the complete book and invalidates old row handles. Do not write from callbacks
/// or every repaint. A rejected request returns false and a non-null reason; no-op edits return unchanged.</remarks>
public static class BookmarkApi
{
    /// <summary>Bookmark contract major version.</summary>
    public static int ApiVersion => 1;
    /// <summary>Whether the enabled NEI window is accessible on this thread. Storage may still be read-only.</summary>
    public static bool IsAvailable => NeiApi.Window != null;
    /// <summary>Name of the permanent default page.</summary>
    public static string DefaultPage => BookmarkBook.DefaultPage;
    /// <summary>Largest accepted quantity, including recipe batches.</summary>
    public static int MaximumQuantity => BookmarkBook.MaximumQuantity;

    /// <summary>Copies the current in-memory book without changing the selection or reading disk.</summary>
    /// <returns>A detached snapshot, or null when the window is unavailable.</returns>
    public static BookmarkSnapshot? GetSnapshot()
    {
        var snapshot = NeiApi.Window?.SnapshotBookmarks();
        NeiApi.Trace("bookmarks", "snapshot", reason: snapshot == null ? "unavailable" : null, count: snapshot?.Entries.Count);
        return snapshot;
    }

    /// <summary>Selects an existing bookmark page and its first screen without editing the book.</summary>
    /// <param name="page">Case-sensitive name from the snapshot.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <returns>True if the requested page is selected.</returns>
    public static bool TrySelectPage(string page, out string? reason) =>
        Request("select_page", out reason, window => window.NavigateApiBookmarks(page));

    /// <summary>Reloads the book from disk using NEI's normal validation and saved page selection.</summary>
    /// <param name="reason">Failure code or null on success.</param>
    /// <returns>True on successful reload. Missing or unreadable files leave the current entries intact.</returns>
    public static bool TryReload(out string? reason) => Request("reload", out reason, window => window.NavigateApiBookmarks(null, reload: true));

    /// <summary>Creates an empty page without selecting it.</summary>
    /// <param name="page">New case-sensitive page name, up to 128 characters.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <returns>True when a new page was saved.</returns>
    public static bool TryAddPage(string page, out string? reason) => Edit("add_page", out reason, (_, book) =>
        HasPage(book, page) ? "page_exists" : book.EnsurePage(page) ? null : "invalid_page_or_limit");

    /// <summary>Deletes a named page. Deleting the active page selects the default page.</summary>
    /// <param name="page">Exact name of an existing non-default page.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <param name="removeEntries">Explicit permission to delete contained rows as well.</param>
    /// <returns>True when the removal was saved.</returns>
    public static bool TryRemovePage(string page, out string? reason, bool removeEntries = false) =>
        Edit("remove_page", out reason, (_, book) => !book.CanRemovePage(page) ? "invalid_page" :
            !removeEntries && book.Page(page).Any() ? "page_not_empty" : book.RemovePage(page) ? null : "invalid_page");

    /// <summary>Adds a plain material row, retaining any existing rows for the same item.</summary>
    /// <param name="page">Existing page name.</param>
    /// <param name="itemId">Catalog browse ID with item:, liquid: or virtual: prefix.</param>
    /// <param name="quantity">Amount in units or mL, from zero through MaximumQuantity.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <param name="group">Group ID to join or create; empty for an ungrouped row.</param>
    /// <returns>True when the new row was saved.</returns>
    public static bool TryAddItem(string page, string itemId, int quantity, out string? reason, string group = "") =>
        Edit("add_item", out reason, (window, book) =>
        {
            if (!HasPage(book, page)) return "invalid_page";
            if (!ValidQuantity(quantity)) return "invalid_quantity";
            if (window.BookmarkMaterial(itemId) is not { } id) return "invalid_item";
            return book.Add(page, id, quantity, group) == null ? "invalid_group_or_limit" : null;
        });

    /// <summary>Adds a catalog recipe with an explicit product and batch count.</summary>
    /// <param name="page">Existing page name.</param>
    /// <param name="recipeKey">Full case-sensitive recipe/source/id key.</param>
    /// <param name="productId">Typed browse ID of a positive output of this recipe.</param>
    /// <param name="quantity">Batches from zero through MaximumQuantity.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <param name="group">Group ID to join or create; empty for an ungrouped row.</param>
    /// <param name="showIngredients">Display ingredients as well as the product.</param>
    /// <returns>True when the new row was saved.</returns>
    public static bool TryAddRecipe(string page, string recipeKey, string productId, int quantity, out string? reason,
        string group = "", bool showIngredients = true) => Edit("add_recipe", out reason, (window, book) =>
    {
        if (!HasPage(book, page)) return "invalid_page";
        if (!ValidQuantity(quantity)) return "invalid_quantity";
        if (window.BookmarkOutput(recipeKey, productId) is not { } output) return "invalid_recipe_or_product";
        return book.Add(page, recipeKey, quantity, group, showIngredients, output) == null ? "invalid_group_or_limit" : null;
    });

    /// <summary>Removes exactly one saved row, even if other rows use the same ID.</summary>
    /// <param name="entry">Row from a current snapshot.</param>
    /// <param name="reason">Failure code or null on success, including stale_entry for an expired row.</param>
    /// <returns>True when the removal was saved.</returns>
    public static bool TryRemoveEntry(BookmarkEntry entry, out string? reason) => Edit("remove_entry", out reason,
        (window, book) => window.CurrentBookmark(book, entry) is { } row && book.Remove(row) ? null : "stale_entry");

    /// <summary>Sets an explicit amount. Manual edits use the panel's shortage and chain ownership rules.</summary>
    /// <param name="entry">Row from a current snapshot.</param>
    /// <param name="quantity">Units, mL or recipe batches from zero through MaximumQuantity. Zero does not remove the row.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <returns>True when the changed amount or display state was saved.</returns>
    public static bool TrySetQuantity(BookmarkEntry entry, int quantity, out string? reason) => Edit("set_quantity", out reason,
        (window, book) => !ValidQuantity(quantity) ? "invalid_quantity" : window.CurrentBookmark(book, entry) is not { } row ?
            "stale_entry" : book.SetAdjustedQuantity(row, quantity, resolveLegacy: true) ? null : "unchanged");

    /// <summary>Moves a row to the end of a page, optionally retaining the whole bracket and its display settings.</summary>
    /// <param name="entry">Current row to move.</param>
    /// <param name="page">Destination page, which must exist.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <param name="entireGroup">Move all grouped rows together instead of ungrouping the selected row.</param>
    /// <returns>True when the new order was saved.</returns>
    public static bool TryMoveToPage(BookmarkEntry entry, string page, out string? reason, bool entireGroup = false) =>
        Edit("move", out reason, (window, book) => window.CurrentBookmark(book, entry) is not { } row ? "stale_entry" :
            !HasPage(book, page) ? "invalid_page" : entireGroup && row.Group.Length == 0 ? "invalid_group" :
            book.DropAtEnd(row, page, entireGroup) ? null : "unchanged");

    /// <summary>Pins a material choice, following the same eligibility and group sharing rules as the panel.</summary>
    /// <param name="entry">Current recipe or requirement row.</param>
    /// <param name="slot">Zero-based input slot, or zero for a standalone requirement.</param>
    /// <param name="itemId">Eligible typed item ID, or null for automatic selection.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <returns>True when the new selection was saved.</returns>
    public static bool TrySetVariant(BookmarkEntry entry, int slot, string? itemId, out string? reason) =>
        Edit("variant", out reason, (window, book) => window.CurrentBookmark(book, entry) is not { } row ? "stale_entry" :
            window.EditApiVariant(book, row, slot, itemId));

    /// <summary>Groups a contiguous range, splitting overlapping groups as in the panel.</summary>
    /// <param name="first">First row from a current snapshot.</param>
    /// <param name="last">Last row on the same page, inclusive.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <returns>True when the new group was saved. Read a fresh snapshot to get its ID.</returns>
    public static bool TryGroup(BookmarkEntry first, BookmarkEntry last, out string? reason) => Edit("group", out reason,
        (window, book) => window.CurrentBookmark(book, first) is not { } a || window.CurrentBookmark(book, last) is not { } b ?
            "stale_entry" : a.Page != b.Page ? "different_pages" : book.GroupRange(a, b) ? null : "unchanged");

    /// <summary>Dissolves a group while retaining all of its rows.</summary>
    /// <param name="page">Existing page name.</param>
    /// <param name="group">Nonempty group ID.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <returns>True when the group was dissolved and saved.</returns>
    public static bool TryUngroup(string page, string group, out string? reason) => Edit("ungroup", out reason,
        (_, book) => book.Ungroup(page, group) ? null : "invalid_group");

    /// <summary>Changes only the specified display options of one group or ungrouped lane. Never starts crafting.</summary>
    /// <param name="page">Existing page name.</param>
    /// <param name="group">Existing group ID or empty for the ungrouped lane.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <param name="compact">Use compact layout, or null to leave unchanged.</param>
    /// <param name="chain">Enable crafting chain calculations, or null to leave unchanged.</param>
    /// <param name="collapsed">Fold the group, or null to leave unchanged.</param>
    /// <returns>True when at least one option changed and was saved.</returns>
    public static bool TrySetGroupDisplay(string page, string group, out string? reason, bool? compact = null,
        bool? chain = null, bool? collapsed = null) => Edit("group_display", out reason, (_, book) =>
    {
        if (!HasPage(book, page)) return "invalid_page";
        if (group == null || group.Length != 0 && !book.Page(page).Any(row => row.Group == group)) return "invalid_group";
        bool changed = false;
        if (compact.HasValue && compact != book.IsCompact(page, group)) changed |= book.ToggleCompact(page, group);
        if (chain.HasValue && chain != book.IsChainEnabled(page, group)) changed |= book.ToggleChain(page, group);
        if (collapsed.HasValue && collapsed != book.IsCollapsed(page, group)) changed |= book.ToggleCollapsed(page, group);
        return changed ? null : "unchanged";
    });

    /// <summary>Sets a material preference without changing any preferred recipe.</summary>
    /// <param name="itemId">Typed catalog ID. Missing items can still be unfavorited.</param>
    /// <param name="favorite">Desired explicit material preference.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <returns>True when the preference changed and was saved.</returns>
    public static bool TrySetFavoriteMaterial(string itemId, bool favorite, out string? reason) => Edit("favorite_material",
        out reason, (window, book) =>
        {
            string? id = favorite ? window.BookmarkMaterial(itemId) : itemId;
            if (id == null || !BookmarkBook.ValidMaterialId(id)) return "invalid_item";
            if (book.IsFavoriteMaterial(id) == favorite) return "unchanged";
            return book.ToggleFavoriteMaterial(id) ? null : "limit";
        });

    /// <summary>Sets or clears one product's preferred recipe while preserving other outputs of legacy favorites.</summary>
    /// <param name="productId">Typed product ID.</param>
    /// <param name="recipeKey">Full recipe/source/id key producing the product, or null to clear.</param>
    /// <param name="reason">Failure code or null on success.</param>
    /// <returns>True when the route changed and was saved.</returns>
    public static bool TrySetFavoriteRoute(string productId, string? recipeKey, out string? reason) =>
        Edit("favorite_route", out reason, (window, book) => window.EditBookmarkRoute(book, productId, recipeKey));

    private static bool HasPage(BookmarkBook book, string page) => page == DefaultPage || book.PageNames.Contains(page);
    private static bool ValidQuantity(int quantity) => quantity >= 0 && quantity <= MaximumQuantity;

    private static bool Edit(string action, out string? reason, Func<NeiWindow, BookmarkBook, string?> change) =>
        Request(action, out reason, window => window.EditBookmarks(change));

    private static bool Request(string action, out string? reason, Func<NeiWindow, string?> request)
    {
        try
        {
            reason = NeiApi.Window is not { } window ? "unavailable" : NeiApi.Busy ? "busy" : request(window);
        }
        catch (Exception error)
        {
            NeiApi.Trace("bookmarks", "error", id: action, reason: error.GetType().Name);
            reason = "error";
        }
        NeiApi.Trace("bookmarks", action, reason: reason);
        return reason == null;
    }
}
