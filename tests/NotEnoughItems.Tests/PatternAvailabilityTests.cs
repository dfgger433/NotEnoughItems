using System.Reflection;
using NotEnoughItems;
using ModelRecipe = NotEnoughItems.Recipe;

internal static class PatternAvailabilityTests
{
    internal static void Run()
    {
        const string provider = "fixture.pattern-provider", id = "item:provider-bench";
        var original = new ModelRecipe("bench", "fixture", [], [new("provider-bench")], source: provider);
        var alternate = new ModelRecipe(original.Id, "fixture", [], [new("provider-bench")], source: "fixture.alternate");
        var edited = new ModelRecipe(original.Id, "fixture", [], [new("provider-bench", 2)], source: provider);
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("provider-bench", "Known output"));
        catalog.RegisterRecipe(original);
        catalog.RegisterRecipe(alternate);
        string root = Path.Combine(AppContext.BaseDirectory, "pattern-availability-" + Guid.NewGuid().ToString("N"));
        try
        {
            var library = new RecipePatternLibrary(root);
            Check(library.TrySave(original, id, out _), "Encode the installed provider's recipe.");
            var path = Path.Combine(root, "patterns.json");
            var saved = File.ReadAllBytes(path);
            var query = new OrderPatternQuery();
            var stock = new Dictionary<string, double> { [id] = 5 };
            IReadOnlyList<OrderPatternRow> Rows(OrderPatternView view, string search = "") =>
                query.GetRows(catalog, library.Patterns, stock, search, view: view);
            var active = Rows(OrderPatternView.Terminal).Single();
            Check(active.Recipe == original && active.StoredAmount == 5, "Installed patterns show stock and the exact encoded recipe.");

            Check(library.TrySetManualOnly(id, true, out _) && Rows(OrderPatternView.Terminal).Count == 0 &&
                Rows(OrderPatternView.Management).Single() is { IsCraftable: false, Recipe: not null, StoredAmount: 5 } &&
                library.RequiresManualCraft(id, original, catalog) && !library.RequiresManualCraft(id, alternate, catalog),
                "Only the matching formula is excluded from automation; its details and stock remain available.");
            CheckBlockedPlan(catalog, root, id);
            Check(library.TrySetManualOnly(id, false, out _) && Rows(OrderPatternView.Terminal).Single().Recipe == original,
                "Turning off manual crafting immediately restores the terminal row.");

            catalog.ClearSource(provider);
            // Do this before a library reload so the same cached row sees the revision change.
            Check(Rows(OrderPatternView.Terminal).Count == 0 && query.TotalCount == 0 && query.HasSavedPatterns,
                "Uninstalling must immediately hide the row, even when that item is still registered and stocked.");
            library = new RecipePatternLibrary(root);
            Check(library.Reload() && library.Issues.Count == 0 && library.Patterns.Count == 1,
                "Absent content is not storage corruption and must survive a fresh library load.");
            var placeholder = Rows(OrderPatternView.Management, "@" + provider).Single();
            Check(placeholder.Recipe == null && !placeholder.IsCraftable && placeholder.OutputId == id &&
                placeholder.Pattern.Source == provider && placeholder.Pattern.RecipeId == original.Id &&
                placeholder.Pattern.Signature == RecipePattern.Fingerprint(original), "The placeholder retains the exact saved identity and remains searchable.");
            Check(Rows(OrderPatternView.Terminal, "@" + provider).Count == 0,
                "Switching back with the same search cannot reuse a cached management row.");
            CheckBlockedPlan(catalog, root, id);

            catalog.RegisterRecipe(edited);
            Check(Rows(OrderPatternView.Terminal).Count == 0 && Rows(OrderPatternView.Management).Single().Recipe == null,
                "Neither another source nor a changed formula at the same identity may pick up this order.");
            catalog.RegisterRecipe(original);
            Check(Rows(OrderPatternView.Terminal).Single().Recipe == original &&
                Rows(OrderPatternView.Management).Single().Recipe == original && File.ReadAllBytes(path).SequenceEqual(saved),
                "Reinstalling the original formula restores ordering without writing or re-encoding.");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private static void CheckBlockedPlan(Catalog catalog, string root, string id)
    {
        // Call the assembled plugin planner against a freshly loaded library of its own type.
        var assembly = typeof(Catalog).Assembly;
        var libraryType = assembly.GetType("NotEnoughItems.RecipePatternLibrary", true)!;
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var stored = Activator.CreateInstance(libraryType, instance, null, [root], null)!;
        Check((bool)libraryType.GetMethod("Reload", instance)!.Invoke(stored, [])!, "The plugin loads the unavailable stored pattern.");
        var planner = assembly.GetType("NotEnoughItems.PatternOrderPlanner", true)!;
        var method = planner.GetMethod("Plan", BindingFlags.Static | BindingFlags.NonPublic, null,
            [typeof(Catalog), libraryType, typeof(string), typeof(int), typeof(IReadOnlyDictionary<string, int>)], null)!;
        var plan = method.Invoke(null, [catalog, stored, id, 1, new Dictionary<string, int> { [id] = 5 }])!;
        var steps = (System.Collections.IEnumerable)plan.GetType().GetProperty("Steps")!.GetValue(plan)!;
        var diagnostics = (System.Collections.IEnumerable)plan.GetType().GetProperty("Diagnostics")!.GetValue(plan)!;
        Check(!steps.Cast<object>().Any() && diagnostics.Cast<object>().Any(),
            "An unavailable root cannot become a crafting plan through carried stock or another producer.");
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
