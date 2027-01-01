using System.Reflection;
using System.Runtime.CompilerServices;
using NotEnoughItems;
using Row = NotEnoughItems.Recipe;

internal static class NeiApiTests
{
    private const string Owner = "test.api.global", Id = "item:api.plate";
    private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void InterruptedReplacement()
    {
        var catalog = new Catalog();
        var original = new Row("original", "press", [], [new(Id)], source: Owner);
        catalog.ReplaceSource(Owner, [new("press", "Original")], [original]);
        static IEnumerable<Row> Interrupted()
        {
            yield return new Row("partial", "press", [], [new(Id)], source: Owner);
            throw new InvalidOperationException("interrupted");
        }
        try
        {
            catalog.ReplaceSource(Owner, [new("press", "Partial")], Interrupted());
            throw new InvalidOperationException("The failed enumeration should be reported to the caller.");
        }
        catch (InvalidOperationException error) when (error.Message == "interrupted") { }
        catalog.Refresh();
        Check(catalog.GetRecipesProducing(Id).Single() == original &&
              catalog.RecipeCategories.Single(c => c.Id == "press").Name == "Original",
              "A later refresh must not publish half of an interrupted source replacement.");
    }

    internal static void Run()
    {
        var product = typeof(NeiApi).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
        var registered = typeof(Plugin).GetCustomAttribute<BepInEx.BepInPlugin>()!.Version;
        Check(NeiApi.PluginVersion == product && registered.ToString() == product.Split('-')[0],
              "Expose the full release version while keeping BepInEx registration numeric.");
        Check(!NeiApi.IsAvailable && NeiApi.ApiVersion == 1 &&
              NeiApi.Modules.Count == 8 && NeiApi.Modules["BOOKMARKS"] == typeof(BookmarkApi) &&
              NeiApi.Modules.Values.All(t => t.GetProperty("ApiVersion")?.GetValue(null) is 1) &&
              NeiApi.Catalog == RecipeApi.Catalog && !NeiApi.TryDefer(Owner, () => { }) &&
              !RecipeApi.TryOpenLookup(Id, false, out var reason) && reason == "unavailable" &&
              !OrderApi.TryDeletePattern(Id, out reason) && reason == "unavailable", "Probe before startup.");
        using var storage = new BookmarkStorageTests.TestDirectory();
        var config = storage.OpenConfig(false);
        var plugin = RuntimeHelpers.GetUninitializedObject(typeof(Plugin));
        typeof(Plugin).GetField("_language", Instance)!.SetValue(plugin, config.Bind("test", "language", "en"));
        var type = typeof(NeiApi).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var window = Activator.CreateInstance(type, Instance, null, [plugin, config, storage.Patterns], null)!;
        var patterns = type.GetField("_orderPatterns", Instance)!;
        patterns.SetValue(window, patterns.FieldType.GetMethod("ReadSnapshot", Static)!.Invoke(null, [storage.Patterns]));
        var diagnostics = typeof(NeiApi).Assembly.GetType("NotEnoughItems.NeiDiagnostics", true)!;
        var sink = diagnostics.GetMethod("SetSink", Static)!;
        var log = new List<string>();
        void Attach() => typeof(OrderApi).GetMethod("Attach", Static)!.Invoke(null, [window, (Func<string?>)(() => null)]);
        void Detach() => typeof(OrderApi).GetMethod("Detach", Static)!.Invoke(null, [window]);
        void Drain() => typeof(NeiApi).GetMethod("DrainPending", Static)!.Invoke(null, null);
        void Reset() => type.GetMethod("ResetView", Instance)!.Invoke(window, null);
        var row = new Row("a", "test.api.press", [new("api.stock")], [new(Id)], source: Owner);
        var alt = new Row("b", row.CategoryId, [new("api.scrap")], [new(Id)], source: Owner);
        var display = new Row("display", row.CategoryId, [], [new(Id)]);
        const string Other = "other.api";
        try
        {
            Attach();
            // ReplaceSource owns the batch, but old providers can leave Recipe.Source at its default.
            var first = new Row("same", "press", [], [new(Id)]);
            var second = new Row("same", "press", [], [new(Id)]);
            RecipeApi.ReplaceSource(Owner, [], [first]);
            RecipeApi.ReplaceSource(Other, [], [second]);
            Check(!BookmarkApi.TryAddRecipe("0", second.BookmarkKey, Id, 1, out reason) && reason == "invalid_recipe_or_product" &&
                  !BookmarkApi.TrySetFavoriteRoute(Id, first.BookmarkKey, out reason) && reason == "invalid_recipe_or_product" &&
                  !OrderApi.TryEncodePattern(Id, second, out reason) && reason == "invalid_producer" &&
                  !File.Exists(storage.Bookmarks) && OrderApi.GetPatterns().Count == 0,
                  "Never silently persist the first producer when the saved identity is ambiguous.");
            var scoped = new Row("same", "press", [], [new(Id)], source: Other);
            RecipeApi.ReplaceSource(Other, [], [scoped]);
            Check(BookmarkApi.TryAddRecipe("0", scoped.BookmarkKey, Id, 1, out _) &&
                  BookmarkApi.GetSnapshot()!.Entries.Single().Id == scoped.BookmarkKey &&
                  OrderApi.TryEncodePattern(Id, scoped, out _) && OrderApi.GetPatterns().Single().Source == Other &&
                  OrderApi.TryDeletePattern(Id, out _), "Distinct source names disambiguate identical local IDs.");
            RecipeApi.ClearSource(Other);
            RecipeApi.ReplaceSource(Owner, [new(row.CategoryId)], [row, alt]);
            RecipeDisplayApi.RegisterMethod(Owner, new(row.CategoryId, "Demo"), [display]);
            NeiApi.Catalog.RegisterItem(new CatalogItem("api.plate", source: Owner));
            OrderApi.RegisterPlanTooltip(Owner, _ => null);
            RecipeApi.RegisterPlanTooltip(Owner, _ => null);
            SettingsApi.RegisterToggle(Owner, "enabled", "Not logged", () => throw new Exception("private"), _ => { });
            SettingsApi.RegisterToggle(Other, "enabled", "Neighbor", () => true, _ => { });
            sink.Invoke(null, [(Action<string>)log.Add]);
            type.GetMethod("RequestDebugSnapshot", Instance)!.Invoke(window, null);
            type.GetMethod("FlushDebugSnapshot", Instance)!.Invoke(window, null);
            Check(log.Any(s => s.Contains("[api.snapshot]") && s.Contains("entry=NotEnoughItems.BookmarkApi")) &&
                  log.Any(s => s.Contains("module=methods source=\"test.api.global\"")) &&
                  log.Any(s => s.Contains("module=settings source=\"test.api.global\" id=\"enabled\"")) &&
                  !log.Any(s => s.Contains("callback_error")), "Debug snapshot lists existing providers without calling them.");
            Check(!SettingsApi.TryGetToggle(Owner, "enabled", out _) && log.Any(s => s.Contains("[api.settings]") &&
                s.Contains("callback_error") && s.Contains("test.api.global")), "Provider failures are attributed.");
            static void BrokenSubscriber(string _, int __) => throw new InvalidOperationException("private");
            OrderApi.OrderCancelled += BrokenSubscriber;
            try { typeof(OrderApi).GetMethod("Cancelled", Static)!.Invoke(null, [Id, 1]); }
            finally { OrderApi.OrderCancelled -= BrokenSubscriber; }
            Check(log.Any(s => s.Contains("[api.orders]") && s.Contains("action=callback_error") &&
                s.Contains("OrderCancelled") && s.Contains("InvalidOperationException")), "Identify the failed event without logging its payload.");
            TooltipApi.Register(Owner, "line\nforge", _ => null);
            Check(log.Any(s => s.Contains("line\\u000Aforge")) && !log.Any(s => s.Contains("private") || s.Contains("Not logged")),
                "API diagnostics escape identifiers and omit setting labels, values and exception text.");
            var tabs = RecipeApi.GetMethods(Id);
            Check(tabs.Count == 2 && tabs[0].Recipes.SequenceEqual([row, alt]) && tabs[1].DisplayOnly &&
                  tabs[1].Recipes.Single() == display && RecipeApi.GetMethods("item:api.stock", true).Single().Recipes.Single() == row &&
                  !RecipeApi.TryOpenLookup(Id, false, out reason, "bad") && reason == "unknown_method" &&
                  RecipeApi.TryOpenLookup(Id, false, out reason, tabs[1].Id) && Equals(type.GetField("_method", Instance)!.GetValue(window), tabs[1].Id) &&
                  !OrderApi.TryEncodePattern(Id, row, out reason) && reason == "busy", "Lookup and actual tab selection share inspector rows and reject mutations.");
            Reset();
            Check(!OrderApi.TryEncodePattern(Id, display, out reason) && reason == "invalid_producer" &&
                  OrderApi.TryEncodePattern(Id, row, out reason) && OrderApi.TrySetManualOnly(Id, true, out reason) &&
                  !OrderApi.TryEncodePattern(Id, alt, out reason) && reason == "pattern_exists" &&
                  OrderApi.TryEncodePattern(Id, alt, out reason, replace: true) &&
                  OrderApi.GetPatterns().Single() is { RecipeId: "b", ManualOnly: true } &&
                  !OrderApi.TryRequestOrder(Id, 2, out reason) && reason == "manual_only" &&
                  log.Any(s => s.Contains("[api.orders]") && s.Contains("manual_only") && s.Contains("count=2")),
                "Only actual producers are encodable, replacement requires consent and keeps manual-only status.");
            Check(OrderApi.TrySetManualOnly(Id, false, out reason) && OrderApi.TryDeletePattern(Id, out reason) &&
                  !OrderApi.TryDeletePattern(Id, out reason) && reason == "missing_pattern" &&
                  RecipePatternLibrary.ReadSnapshot(storage.Patterns).Patterns.Count == 0, "Edits use the real library.");
            Check(OrderApi.TryEncodePattern(Id, row, out reason), "Save pattern before external change.");
            string path = Path.Combine(storage.Patterns, "patterns.json");
            File.WriteAllText(path, "broken");
            Check(!OrderApi.TryDeletePattern(Id, out reason) && reason == "write_failed" && File.ReadAllText(path) == "broken" &&
                OrderApi.GetPatterns().Count == 1, "Do not clobber externally changed data.");

            int calls = 0;
            Check(NeiApi.TryDefer(Other, () => { NeiApi.ClearSource(" TEST.API.GLOBAL "); NeiApi.TryDefer(Other, () => calls++); }) &&
                  NeiApi.TryDefer(Owner, () => calls += 100) && NeiApi.TryDefer(Other, () => throw new Exception("private")) &&
                  NeiApi.TryDefer(Other, () => calls++), "Queue operations.");
            Drain();
            Check(calls == 1 && RecipeApi.GetMethods(Id).Count == 0 && !NeiApi.Catalog.TryGetItem(Id, out _) &&
                !OrderApi.RemovePlanTooltip(Owner) && !RecipeApi.RemovePlanTooltip(Owner) && !TooltipApi.Remove(Owner, "line\nforge") &&
                !SettingsApi.RemoveSetting(Owner, "enabled") && SettingsApi.TryGetToggle(Other, "enabled", out var enabled) && enabled &&
                tabs[1].Recipes.Single() == display && OrderApi.GetPatterns().Count == 1,
                "Unloading just one source removes queued work and contributions, not player data or prior snapshots.");
            Drain();
            Check(calls == 2 && !log.Any(s => s.Contains("private")), "Nested work waits for the next update; exceptions are isolated.");
            for (int i = 0; i < 64; i++) Check(NeiApi.TryDefer(Owner, () => calls++), "Bounded queue accepts up to capacity.");
            Check(!NeiApi.TryDefer(Owner, () => calls++), "Queue is bounded.");
            Detach(); Attach(); Drain();
            Check(calls == 2, "Disabling cleans up the deferred queue.");
        }
        finally
        {
            sink.Invoke(null, [null]);
            Detach();
            NeiApi.ClearSource(Owner);
            NeiApi.ClearSource(Other);
        }
    }
}
