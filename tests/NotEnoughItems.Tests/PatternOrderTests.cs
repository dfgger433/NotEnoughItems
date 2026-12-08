using System.Collections;
using System.Reflection;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class PatternOrderTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Type Library = PluginType("RecipePatternLibrary");
    private static readonly MethodInfo Planner = PluginType("PatternOrderPlanner").GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
        .Single(m => m.Name == "Plan" && m.GetParameters().Length == 7);

    internal static void Run()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "nei-patterns-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try { Verify(directory); }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void Verify(string directory)
    {
        object Open() => Activator.CreateInstance(Library, Members, null, [directory], null)!;
        var lib = Open();
        var catalog = new Catalog();
        Formula Recipe(string id, RecipeIngredient[] inputs, RecipeOutput[] outputs, string source = "pattern-test")
        {
            var formula = new Formula(id, "pattern-test", inputs, outputs, source: source);
            catalog.RegisterRecipe(formula);
            return formula;
        }
        bool Save(Formula formula, string product) => (bool)Call(lib, "TrySave", formula, product, null)!;
        bool Delete(string product) => (bool)Call(lib, "TryDelete", product, null)!;
        object[] route = [];
        object Plan(string product, int count = 1, Dictionary<string, int>? stock = null, Dictionary<string, int>? nearby = null)
        {
            object?[] args = [catalog, lib, product, count, stock, null, nearby];
            object plan = Planner.Invoke(null, args)!;
            route = ((IEnumerable)args[5]!).Cast<object>().ToArray();
            foreach (var step in Rows(plan, "Steps"))
                Check(ReferenceEquals(Prop<object>(route[Prop<int>(step, "EntryIndex")], "Recipe"), Prop<object>(step, "Recipe")),
                    "Every preview step must address its own exact execution recipe.");
            return plan;
        }

        var smelt = Recipe("smelt", [new("ore", 2)], [new("ingot", 3), new("sludge", 1, isLiquid: true)]);
        var alternative = Recipe("smelt", [], [new("ingot", 21)], source: "other-provider");
        var gear = Recipe("gear", [new("ingot", 2), new("tool", isCatalyst: true), new("tool", isCatalyst: true)], [new("gear", 2)]);
        Check(!Save(smelt, "item:sludge") && !Save(smelt, "") && !Save(smelt, "ingot"), "Encoding requires a typed, positive output of the selected recipe.");
        Check(Save(smelt, "liquid:sludge") && Save(alternative, "item:ingot") && Save(smelt, "item:ingot") && Save(gear, "item:gear"),
            "A second recipe replaces just the explicitly encoded output.");
        lib = Open();
        Check((bool)Call(lib, "Reload")! && Rows(lib, "Patterns").Length == 3, "All three outputs survive a new library instance.");
        var encoded = Call(lib, "Find", "ITEM:INGOT")!;
        Check(ReferenceEquals(Call(encoded, "Resolve", catalog), smelt), "Provider and recipe ID both participate in route identity.");

        var onHand = new Dictionary<string, int> { ["gear"] = 900, ["ingot"] = 2, ["tool"] = 1 };
        var plan = Plan("item:gear", 5, onHand, new() { ["item:ore"] = 1 });
        var steps = Rows(plan, "Steps");
        Check(steps.Select(s => Prop<object>(s, "Recipe")).SequenceEqual([smelt, gear]) &&
            steps.Select(s => Prop<int>(s, "Batches")).SequenceEqual([2, 3]), "An order is new output; round each remaining material demand to complete batches.");
        Expect(plan, "Results", "item:gear", 5); Expect(plan, "Surplus", "item:gear", 1);
        Expect(plan, "Surplus", "item:ingot", 2); Expect(plan, "Surplus", "liquid:sludge", 2);
        Expect(plan, "Missing", "item:ore", 3); Expect(plan, "Inputs", "item:tool", 1);
        Check(onHand["ingot"] == 2 && Rows(plan, "Missing").Length == 1 && Rows(plan, "Links").Any(link =>
            Prop<int?>(link, "ProducerEntryIndex") == Prop<int>(steps[0], "EntryIndex") && Prop<int?>(link, "ConsumerEntryIndex") == Prop<int>(steps[1], "EntryIndex") &&
            Prop<string>(link, "ItemId") == "item:ingot" && Prop<double>(link, "Quantity") == 4), "Shares exact planned allocations, reuses tools, and keeps stock snapshots read-only.");
        Check(!Rows(Plan("item:gear", 1, new() { ["ingot"] = 2, ["tool"] = 1 }), "Missing").Any(), "Stock covers every input without crafting a dependency.");

        Check(Delete("item:ingot") && (bool)Call(lib, "Reload")!, "Deleting an encoded output persists.");
        plan = Plan("item:gear");
        Check(Rows(plan, "Steps").Length == 1, "Neither an unencoded catalog alternative nor encoding a coproduct enables a producer.");
        Expect(plan, "Missing", "item:ingot", 2);
        plan = Plan("item:ingot", 4, new() { ["ingot"] = 100 });
        Check(Rows(plan, "Steps").Length == 0 && Has(plan, "MissingRecipe"), "A fresh production request with no encoded route is incomplete.");
        Expect(plan, "Missing", "item:ingot", 4);

        var first = Recipe("cycle1", [new("beta")], [new("alpha")]);
        var second = Recipe("cycle2", [new("alpha")], [new("beta")]);
        Check(Save(first, "item:alpha") && Save(second, "item:beta"), "Encode both cycle participants.");
        plan = Plan("item:alpha");
        Check(Has(plan, "Cycle") && Rows(plan, "Steps").Length == 2, "Diagnose a cycle before crediting its speculative outputs.");
        Expect(plan, "Missing", "item:alpha", 1);
        plan = Plan("item:alpha", stock: new() { ["alpha"] = 1 });
        Check(!Rows(plan, "Missing").Any() && !Rows(plan, "Diagnostics").Any(), "A carried seed breaks the loop.");

        var b = Recipe("from-ore", [new("ore")], [new("B"), new("A")]);
        var ab = Recipe("assemble-ab", [new("A"), new("B")], [new("AB")]);
        Check(Save(b, "item:B") && Save(ab, "item:AB"), "Encode a coproduct producer and a consumer with reversed ingredient order.");
        plan = Plan("item:AB", stock: new() { ["ore"] = 1 });
        Check(!Rows(plan, "Missing").Any() && Rows(plan, "Surplus").Length == 0, "A later producer can cover an earlier leaf with an actual coproduct.");
        var locked = Recipe("needs-seed", [new("seed")], [new("sprout"), new("seed")]);
        Check(Save(locked, "item:sprout"), "Encode a seed-returning recipe.");
        Expect(Plan("item:sprout"), "Missing", "item:seed", 1);

        var tool = Recipe("rough-tool", [], [new("hammer", condition: .4f)]);
        var hammering = Recipe("hammering", [new("hammer", isCatalyst: true), new("hammer", isCatalyst: true, minimumCondition: .9f)], [new("panel")]);
        Check(Save(tool, "item:hammer") && Save(hammering, "item:panel"), "Encode a low-condition tool and its uses.");
        plan = Plan("item:panel");
        Expect(plan, "Missing", "item:hammer", 1);
        Check(Prop<RecipeIngredient>(Rows(plan, "Missing").Single(), "Ingredient").MinimumCondition == .9f,
            "The supplied rough tool must not hide a stricter unsatisfied retained-tool slot.");

        catalog.RegisterItem(new CatalogItem("fiber", tags: ["order-weave"]));
        var weave = Recipe("weave", [new("", 2, requiredTag: "order-weave")], [new("cloth")]);
        Check(Save(weave, "item:cloth"), "Encode a generic-input pattern.");
        plan = Plan("item:cloth", stock: new() { ["fiber"] = 2 });
        Check(!Rows(plan, "Missing").Any() && Prop<IReadOnlyDictionary<int, string>>(route.Single(), "PreferredIngredients")[0] == "item:fiber",
            "The route pins exactly the material shown in the preview.");
        Check(Has(Plan("item:cloth"), "RequirementUnresolved"), "No usable generic candidate is diagnosed.");

        Recipe("gear", [new("new-raw")], [new("gear", 20)]);
        plan = Plan("item:gear");
        Check(Has(plan, "MissingRecipe") && !Rows(plan, "Steps").Any(), "A provider changing the same recipe ID requires re-encoding.");
        string broken = Path.Combine(directory, "broken.json");
        File.WriteAllText(broken, "{not-json");
        lib = Open();
        Check(!(bool)Call(lib, "Reload")! && Rows(lib, "Issues").Length == 1 && Call(lib, "Find", "item:cloth") != null,
            "A corrupt file is reported while unrelated valid patterns still load.");
        Check(!Rows(Plan("item:cloth", stock: new() { ["fiber"] = 2 }), "Missing").Any(), "Healthy patterns remain usable after a partial reload.");
    }

    private static Type PluginType(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static object? Call(object instance, string name, params object?[] args) => instance.GetType().GetMethod(name, Members)!.Invoke(instance, args);
    private static T Prop<T>(object instance, string name) => (T)instance.GetType().GetProperty(name, Members)!.GetValue(instance)!;
    private static object[] Rows(object instance, string name) => Prop<IEnumerable>(instance, name).Cast<object>().ToArray();
    private static bool Has(object plan, string code) => Rows(plan, "Diagnostics").Any(d => Prop<object>(d, "Code").ToString() == code);
    private static void Expect(object plan, string group, string id, double units) => Check(Rows(plan, group).Any(a =>
        Prop<string>(a, "ItemId") == id && Prop<double>(a, "Quantity") == units), $"Expected {units} units of {id} in {group}.");
    private static void Check(bool pass, string description) { if (!pass) throw new InvalidOperationException(description); }
}
