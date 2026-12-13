using System.Collections;
using System.Reflection;
using BepInEx.Configuration;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class LeafShortageTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    internal static void Run()
    {
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"nei-leaf-shortages-{Guid.NewGuid():N}"));
        try
        {
            var catalog = new Catalog();
            var patterns = New("RecipePatternLibrary", directory.FullName);
            void Encode(Formula recipe)
            {
                catalog.RegisterRecipe(recipe);
                Check((bool)Call(patterns, "TrySave", recipe, recipe.Outputs[0].BrowseId, null)!, $"Encode {recipe.Id}.");
            }

            Encode(new Formula("extract", "lab", [new("slurry", 250, isLiquid: true)], [new("extract", 25, isLiquid: true)]));
            Encode(new Formula("mix", "lab", [new("extract", 25, isLiquid: true)], [new("blend", 1, isLiquid: true)]));
            Encode(new Formula("grow", "lab", [new("starter", 20, isLiquid: true)], [new("culture", 25, isLiquid: true)]));
            Encode(new Formula("harvest", "lab", [new("culture", 25, isLiquid: true)],
                [new("sample"), new("starter", 30, isLiquid: true)]));

            var config = new ConfigFile(Path.Combine(directory.FullName, "test.cfg"), saveOnInit: false) { SaveOnConfigSet = false };
            var window = New("NeiWindow", null, config, directory.FullName);
            SetField(window, "_catalog", catalog);
            SetField(window, "_orderPatterns", patterns);
            SetField(window, "_orderMode", true);
            var book = Field<object>(window, "_book");

            object Preview(string target)
            {
                Check(Call(window, "BeginOrderDraft", target, "test")?.ToString() == "Amount", $"Open the encoded order for {target}.");
                Call(window, "RefreshOrderPlan", target, 1);
                return Field<object>(window, "_orderPlan");
            }

            const string blend = "liquid:blend";
            var plan = Preview(blend);
            Check(Bill(plan, "ExternalShortages").SequenceEqual([("liquid:slurry", 250d)]) && !Bill(plan, "StartupShortages").Any(),
                "Only the 250 mL leaf input belongs on the shopping list, not the unmade extract.");
            var preview = New("PlanPreviewModel", plan, null);
            Check(Material(preview, "liquid:slurry") == (0d, 250d, 0d) && Material(preview, "liquid:extract") == (25d, 0d, 0d),
                "The material summary shows slurry as missing and all 25 mL of extract as still to make.");
            var statuses = Rows(Prop<object>(preview, "Status"), "Steps");
            Check(statuses.Select(s => Prop<object>(s, "Health").ToString()).SequenceEqual(["BlockedHere", "BlockedUpstream"]) &&
                statuses.All(s => !Prop<bool>(s, "CanComplete")), "The missing leaf blocks extraction directly and blending through its upstream dependency.");
            Check(Call(window, "CancelOrderPlan", blend, 1, true)?.ToString() == "Changed" &&
                Saved().SequenceEqual([("liquid:blend", 1), ("liquid:slurry", 250)]),
                "Shift-click Add bookmark saves the target first and then the actual external leaf, in mL, with no intermediate output.");

            const string sample = "item:sample";
            plan = Preview(sample);
            // The harvest's own starter coproduct arrives after the grow step needs it. There is
            // no independent starter pattern, so this dependency loop has no explicit Cycle diagnostic.
            Check(!Bill(plan, "ExternalShortages").Any() && !Rows(plan, "Diagnostics").Any() &&
                Bill(plan, "StartupShortages").SequenceEqual([("liquid:starter", 20d)]) &&
                Bill(plan, "Missing").SequenceEqual([("liquid:starter", 20d)]),
                "A downstream coproduct cannot supply its own initial 20 mL; that shortage still blocks execution even without an external row or diagnostic.");
            preview = New("PlanPreviewModel", plan, null);
            Check(Material(preview, "liquid:starter") == (30d, 0d, 20d) && Material(preview, "liquid:culture") == (25d, 0d, 0d),
                "The preview distinguishes the 20 mL startup supply from the 30 mL later yield and keeps the culture as still to make.");
            Check(Field<string>(window, "_orderStartBlock") == "missing_materials" &&
                !(bool)Call(window, "ConfirmOrderPlan", sample, 1, plan)! &&
                Field<string>(window, "_orderStartBlock") == "missing_materials" && !Field<bool>(window, "_producing"),
                "Preview and fresh-stock confirmation both block on startup material before any native crafting handoff.");
            Check(Call(window, "CancelOrderPlan", sample, 1, true)?.ToString() == "Changed" &&
                Saved().SequenceEqual([("liquid:blend", 1), ("liquid:slurry", 250), ("item:sample", 1)]),
                "Shift-click Add bookmark still bookmarks the target, but does not turn startup supply into a missing material.");

            var planner = PluginType("PatternOrderPlanner").GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                .Single(m => m.Name == "Plan" && m.GetParameters().Length == 5);
            var seeded = planner.Invoke(null, [catalog, patterns, sample, 1, new Dictionary<string, int> { ["liquid:starter"] = 20 }])!;
            statuses = Rows(Prop<object>(New("PlanPreviewModel", seeded, null), "Status"), "Steps");
            Check(!Bill(seeded, "Missing").Any() && !Bill(seeded, "StartupShortages").Any() &&
                statuses.Length == 2 && statuses.All(s => Prop<bool>(s, "CanComplete")),
                "Supplying the initial 20 mL allows both recipe steps to complete in the planner.");

            IEnumerable<(string, int)> Saved() => Field<IEnumerable>(book, "Entries").Cast<object>()
                .Select(entry => (Prop<string>(entry, "Id"), Field<int>(entry, "Quantity")));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Type PluginType(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static object New(string type, params object?[] args) => Activator.CreateInstance(PluginType(type), Members, null, args, null)!;
    private static object? Call(object instance, string method, params object?[] args) => instance.GetType().GetMethod(method, Members)!.Invoke(instance, args);
    private static T Prop<T>(object instance, string name) => (T)instance.GetType().GetProperty(name, Members)!.GetValue(instance)!;
    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, Members)!.GetValue(instance)!;
    private static void SetField(object instance, string name, object value) => instance.GetType().GetField(name, Members)!.SetValue(instance, value);
    private static object[] Rows(object instance, string name) => Prop<IEnumerable>(instance, name).Cast<object>().ToArray();
    private static IEnumerable<(string ItemId, double Quantity)> Bill(object plan, string name) => Rows(plan, name)
        .Select(row => (Prop<string>(row, "ItemId"), Prop<double>(row, "Quantity")));
    private static (double Craft, double Missing, double Startup) Material(object preview, string id)
    {
        var row = Rows(preview, "Materials").Single(r => Prop<string>(Prop<object>(r, "Amount"), "ItemId") == id);
        return (Field<double>(row, "Craft"), Field<double>(row, "Missing"), Field<double>(row, "Startup"));
    }
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
}
