using System;
using System.Collections.Generic;

namespace NotEnoughItems;

/// <summary>Identifies independent NEI search boxes that use item search syntax.</summary>
public enum SearchScope
{
    /// <summary>The right-hand item catalog.</summary>
    Catalog,
    /// <summary>The order terminal's encoded pattern library, including management view.</summary>
    Patterns
}

/// <summary>Tests an item during a catalog or pattern search. Keep this synchronous callback cheap and read-only.</summary>
/// <param name="scope">The search box being evaluated.</param>
/// <param name="query">The entire unmodified query, not a single term.</param>
/// <param name="item">A catalog entry, or the resolved output item of an encoded pattern.</param>
/// <returns>For matchers, true adds a match. For filters, false excludes a match.</returns>
public delegate bool SearchPredicate(SearchScope scope, string query, CatalogItem item);

/// <summary>Searches the live catalog and extends the catalog and pattern search boxes on Unity's main thread.</summary>
/// <remarks>
/// Registration is independent of window lifetime. Matchers and filters share case-insensitive (source, id) keys.
/// A search uses one snapshot; registration changes during evaluation apply on the next pass. Results are cached by
/// the UI, so register the same key again when external state affecting a predicate changes. Exceptions are isolated
/// and disable the failing rule for the rest of that pass. Unresolved pattern rows retain their built-in behavior.
/// </remarks>
public static class SearchApi
{
    private sealed class Rule(SearchPredicate predicate, bool filter)
    {
        internal readonly SearchPredicate Predicate = predicate;
        internal readonly bool Filter = filter;
    }

    private static readonly ApiRegistry<Rule> Rules = new("search");
    internal static int Revision => Rules.Revision;

    /// <summary>Search contract major version.</summary>
    public static int ApiVersion => 1;

    /// <summary>Whether this thread can access the live window.</summary>
    public static bool IsAvailable => NeiApi.Window != null;

    /// <summary>Maximum number of UTF-16 code units accepted by either search box.</summary>
    public static int MaximumQueryLength => 160;

    /// <summary>Reads a search box without opening or focusing it.</summary>
    /// <param name="query">Current search text, or an empty string on failure.</param>
    /// <param name="scope">The box to read.</param>
    /// <returns>False for an unknown scope or unavailable window.</returns>
    public static bool TryGetQuery(out string query, SearchScope scope = SearchScope.Catalog)
    {
        query = string.Empty;
        if (NeiApi.Window is not { } window || scope is not (SearchScope.Catalog or SearchScope.Patterns)) return false;
        query = window.GetSearchQuery(scope);
        return true;
    }

    /// <summary>Updates a search box without changing focus or opening a panel. Results refresh on the next UI pass.</summary>
    /// <param name="query">Single-line text up to <see cref="MaximumQueryLength"/> characters; null clears it.</param>
    /// <param name="scope">The box to update.</param>
    /// <returns>False for an unavailable window, invalid input or a request made inside a callback or another request.</returns>
    public static bool TrySetQuery(string? query, SearchScope scope = SearchScope.Catalog)
    {
        var window = NeiApi.Window;
        query ??= string.Empty;
        string? reason = window == null ? "unavailable" : NeiApi.Busy ? "busy" :
            scope is not (SearchScope.Catalog or SearchScope.Patterns) ? "invalid_scope" :
            query.Length > MaximumQueryLength || query.Contains('\r') || query.Contains('\n') || query.Contains('\0')
                ? "invalid_query" : null;
        if (reason == null) window!.SetSearchQuery(scope, query);
        NeiApi.Trace("search", "set_query", id: scope.ToString(), reason: reason, count: query.Length);
        return reason == null;
    }

    /// <summary>Tests built-in catalog syntax only, without running registered rules or requiring a live window.</summary>
    /// <param name="item">Entry whose fields to test, including raw and runtime IDs and the supplied description.</param>
    /// <param name="query">NEI expression, including @source, $category, #description, &amp;id, quotes, exclusions and OR.</param>
    /// <returns>True for a matching non-null item. A null query matches any item.</returns>
    /// <remarks>With a window, also uses the active pinyin dictionary and mod names. For indexed tooltips use <see cref="Search"/>.</remarks>
    public static bool Matches(CatalogItem? item, string? query)
    {
        if (item == null) return false;
        var window = NeiApi.Window;
        return NeiSearch.Matches(query ?? string.Empty, item.SearchText, item.Source, item.CategoryId, item.Description,
            item.SearchIds, window?.SearchPinyin, window == null ? null : NativeTooltip.SourceName);
    }

    /// <summary>Runs a catalog query including extensions, without editing either search box.</summary>
    /// <param name="query">The complete expression; null is an empty query. Description results can expand over later frames.</param>
    /// <returns>A read-only snapshot in UI order across all pages; empty if unavailable, recursive or unable to load the catalog.</returns>
    public static IReadOnlyList<CatalogItem> Search(string? query)
    {
        var window = NeiApi.Window;
        string? reason = window == null ? "unavailable" : Rules.Invoking ? "busy" : null;
        if (reason == null)
        {
            try
            {
                var result = Array.AsReadOnly(window!.SearchCatalog(query ?? string.Empty));
                NeiApi.Trace("search", "query", count: result.Count);
                return result;
            }
            catch (Exception error) { reason = error.GetType().Name; }
        }
        NeiApi.Trace("search", "query", reason: reason);
        return Array.Empty<CatalogItem>();
    }

    /// <summary>Registers or replaces a matcher for candidates missed by built-in search. The first true result wins.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    /// <param name="id">Local rule ID, shared with filters.</param>
    /// <param name="matcher">Return false for queries the matcher does not handle.</param>
    /// <exception cref="ArgumentException">The source or ID is blank, or the delegate is null.</exception>
    public static void RegisterMatcher(string source, string id, SearchPredicate matcher) =>
        Rules.Register(source, id, matcher == null ? null! : new Rule(matcher, false));

    /// <summary>Registers or replaces a filter. Every filter must permit a match, including for an empty query.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    /// <param name="id">Local rule ID, shared with matchers.</param>
    /// <param name="filter">Return true for entries to retain and for scopes the filter does not handle.</param>
    /// <exception cref="ArgumentException">The source or ID is blank, or the delegate is null.</exception>
    public static void RegisterFilter(string source, string id, SearchPredicate filter) =>
        Rules.Register(source, id, filter == null ? null! : new Rule(filter, true));

    /// <summary>Removes one registered matcher or filter.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    /// <param name="id">Local rule ID.</param>
    /// <returns>Whether the key existed.</returns>
    public static bool Remove(string source, string id) => !string.IsNullOrWhiteSpace(id) && Rules.Remove(source, id);

    /// <summary>Removes all matchers and filters belonging to a plugin.</summary>
    /// <param name="source">Owning plugin GUID.</param>
    public static void ClearSource(string source) => Rules.Remove(source);

    // Skip creating a pass (including its closures) when no extensions are registered.
    internal static Func<CatalogItem, bool, bool>? Capture(SearchScope scope, string query) =>
        Rules.Snapshot.Length == 0 || Rules.Invoking ? null : CreatePass(scope, query);

    private static Func<CatalogItem, bool, bool> CreatePass(SearchScope scope, string query)
    {
        var snapshot = Rules.Snapshot;
        HashSet<Rule>? failed = null;
        // Invoke is synchronous and guards against recursion, so the call delegate can be reused for every item.
        CatalogItem candidate = null!;
        bool accepted = false;
        Action<Rule> call = rule => accepted = rule.Predicate(scope, query, candidate);
        return (item, matches) =>
        {
            candidate = item;
            // A custom hit must still pass every filter, including those registered before the matcher.
            return (matches || Evaluate(filter: false)) && Evaluate(filter: true);
        };

        bool Evaluate(bool filter)
        {
            foreach (var entry in snapshot)
            {
                if (entry.Value.Filter != filter || failed?.Contains(entry.Value) == true) continue;
                if (!Rules.Invoke(entry, call))
                    (failed ??= new()).Add(entry.Value);
                else if (accepted != filter) return accepted; // First matching alias or first veto.
            }
            return filter;
        }
    }
}
