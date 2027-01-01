using System.Reflection;
using System.Runtime.CompilerServices;
using NotEnoughItems;

internal static class SearchApiTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    internal static void Run()
    {
        const string source = "test.search", other = "test.search.other", secret = "private-query-must-not-leak";
        const string syntax = "missing | @CasualtiesUnknown $tool #hammer &press -broken \"metal press\"";
        var press = new CatalogItem("press", "Metal press", "Hammer output", "tool");
        var foil = new CatalogItem("foil", "Metal foil", source: "fixture");
        bool Unavailable() => !SearchApi.IsAvailable && !SearchApi.TryGetQuery(out var text) && text == "" &&
            !SearchApi.TrySetQuery(secret) && SearchApi.Search(null).Count == 0;
        Check(SearchApi.ApiVersion == 1 && Unavailable() && SearchApi.Matches(press, syntax) &&
            !SearchApi.Matches(press, syntax + " -$tool") && !SearchApi.Matches(foil, syntax) &&
            SearchApi.Matches(foil, null) && !SearchApi.Matches(null, null), "Built-in matching is independent of UI availability.");

        var assembly = typeof(SearchApi).Assembly;
        var setSink = assembly.GetType("NotEnoughItems.NeiDiagnostics", true)!.GetMethod("SetSink", Static)!
            .CreateDelegate<Action<Action<string>?>>();
        var dir = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"nei-search-api-{Guid.NewGuid():N}"));
        var type = assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var plugin = RuntimeHelpers.GetUninitializedObject(typeof(Plugin));
        var config = new BepInEx.Configuration.ConfigFile(Path.Combine(dir.FullName, "test.cfg"), false) { SaveOnConfigSet = false };
        var window = Activator.CreateInstance(type, Instance, null, [plugin, config, dir.FullName], null)!;
        FieldInfo Field(string name) => type.GetField(name, Instance)!;
        object? Get(string name) => Field(name).GetValue(window);
        bool Dirty() => type.GetProperty("CatalogFilterDirty", Instance)!.GetValue(window) is true;
        IReadOnlyList<CatalogItem> Grid()
        {
            if (Dirty()) type.GetMethod("ApplyFilter", Instance)!.Invoke(window, null);
            return (IReadOnlyList<CatalogItem>)Get("_filtered")!;
        }
        string[] Patterns()
        {
            var rows = (System.Collections.IEnumerable)type.GetMethod("PatternRows", Instance)!.Invoke(window, [4, null, false, null, null])!;
            return rows.Cast<object>().Select(row => (string)row.GetType().GetProperty("OutputId", Instance)!.GetValue(row)!).ToArray();
        }

        var lines = new List<string>();
        bool Logged(string action) => lines.Any(line => line.Contains("[api.search] action=" + action + " ", StringComparison.Ordinal));
        try
        {
            var catalog = new Catalog();
            catalog.RegisterItem(press);
            catalog.RegisterItem(foil);
            var recipe = new NotEnoughItems.Recipe("pressing", "demo", [], [new("foil")], source: "fixture");
            catalog.RegisterRecipe(recipe);
            Field("_catalog").SetValue(window, catalog);
            var libraryType = Field("_orderPatterns").FieldType;
            var library = Activator.CreateInstance(libraryType, Instance, null, [dir.FullName], null)!;
            Field("_orderPatterns").SetValue(window, library);
            Check(libraryType.GetMethod("TrySave", Instance)!.Invoke(library, [recipe, foil.BrowseId, null]) is true,
                "Encode a real pattern for the terminal search.");

            setSink(lines.Add);
            SearchApi.RegisterMatcher(source, "alias", (_, query, item) => query == secret && item == foil);
            typeof(OrderApi).GetMethod("Attach", Static)!.Invoke(null, [window, (Func<string?>)(() => null)]);
            Field("_page").SetValue(window, 5);
            Field("_patternScrollRow").SetValue(window, 5);
            Check(SearchApi.TrySetQuery(secret) && Get("_page") is 0 && Get("_query") is secret &&
                SearchApi.TrySetQuery("*item:foil", SearchScope.Patterns) && Get("_patternScrollRow") is 0 &&
                SearchApi.TryGetQuery(out var text, SearchScope.Patterns) && text == "*item:foil" && Patterns().Single() == foil.BrowseId &&
                Grid().Single() == foil && !Dirty(), "Update independent real search boxes and preserve the terminal's ID alias.");
            Check(!SearchApi.TrySetQuery("multi\nline") && !SearchApi.TrySetQuery(new string('x', SearchApi.MaximumQueryLength + 1)) &&
                !SearchApi.TrySetQuery(null, (SearchScope)99) && !SearchApi.TryGetQuery(out _, (SearchScope)99) &&
                SearchApi.TryGetQuery(out text) && text == secret, "Reject invalid edits without changing the field.");
            bool offThread = false;
            var thread = new Thread(() => offThread = Unavailable());
            thread.Start();
            thread.Join();
            Check(offThread, "A worker thread cannot read or edit the live window.");

            var saved = SearchApi.Search(syntax);
            Check(saved.Single() == press && ((IList<CatalogItem>)saved).IsReadOnly && Get("_query") is secret &&
                Grid().Single() == foil && !SearchApi.Matches(foil, secret), "A catalog query never replaces the player's query or grid.");
            Check(SearchApi.TrySetQuery(secret, SearchScope.Patterns) && Patterns().Single() == foil.BrowseId,
                "A custom match can select an existing pattern by its output.");
            SearchApi.RegisterMatcher(" TEST.SEARCH ", " ALIAS ", (scope, query, item) =>
                scope == SearchScope.Catalog && query == secret && item == press);
            Check(Dirty() && Grid().Single() == press && !Dirty() && Patterns().Length == 0,
                "Replacing the same key invalidates both caches without editing the search text.");
            SearchApi.RegisterFilter(other, "alias", (_, _, item) => item != press);
            Check(Grid().Count == 0 && SearchApi.Search(syntax).Count == 0 && !SearchApi.Remove(other, null!),
                "Independent owners can veto built-in and custom matches without erasing another key.");
            SearchApi.ClearSource(source);
            Check(SearchApi.TrySetQuery(null) && Grid().Contains(foil) && !Grid().Contains(press) &&
                SearchApi.Remove(other, "alias") && !SearchApi.Remove(other, "alias") && Grid().Contains(press),
                "Empty text still applies filters. Clearing one owner or removing one key repairs the grid.");

            int failures = 0;
            bool blocked = false;
            SearchApi.RegisterFilter(source, "broken", (_, _, _) => { failures++; throw new InvalidOperationException(secret); });
            SearchApi.RegisterFilter(source, "once", (_, _, _) =>
            {
                blocked = !SearchApi.TrySetQuery(secret) && SearchApi.Search(null).Count == 0;
                SearchApi.Remove(source, "once");
                return false;
            });
            Check(Grid().Count == 0 && Dirty() && failures == 1 && blocked && Get("_query") is "" &&
                Grid().Contains(press) && !Dirty() && failures == 2, "Exceptions fail open once per pass, and self-removal applies next pass.");
            Check(Logged("register") && Logged("replace") && Logged("remove") && Logged("set_query") && Logged("query") &&
                Logged("callback_error") && lines.All(line => !line.Contains(secret, StringComparison.Ordinal)),
                "Log diagnostics for extension failures and API actions without leaking search text or exception messages.");
        }
        finally
        {
            setSink(null);
            SearchApi.ClearSource(source);
            SearchApi.ClearSource(other);
            typeof(OrderApi).GetMethod("Detach", Static)!.Invoke(null, [window]);
            dir.Delete(true);
        }
        Check(Unavailable(), "The old window is inaccessible after detach.");
    }
}
