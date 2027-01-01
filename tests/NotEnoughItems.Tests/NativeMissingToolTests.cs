using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class NativeMissingToolTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static Type PluginType(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static object New(string name, params object?[] args) => Activator.CreateInstance(PluginType(name), Members, null, args, null)!;
    private static T Prop<T>(object obj, string name) => (T)obj.GetType().GetProperty(name, Members)!.GetValue(obj)!;
    private static object[] Rows(object obj, string name) => Prop<IEnumerable>(obj, name).Cast<object>().ToArray();
    private static double Units(object row, string field) => (double)row.GetType().GetField(field, Members)!.GetValue(row)!;
    private static string Id(object amount) => Prop<string>(amount, "ItemId");
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    internal static void Run()
    {
        var oldItems = Item.GlobalItems;
        var oldPool = ItemLootPool.pool;
        var oldRecipes = Recipes.recipes;
        var oldLanguage = Locale.currentLang;
        var temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "nei-native-tools-" + Guid.NewGuid().ToString("N")));
        try
        {
            // A non-null language keeps vanilla setup from trying to load PlayerPrefs outside Unity.
            Locale.currentLang = new Language();
            Item.SetupItems();
            Recipes.SetUpRecipes();
            if (Environment.GetEnvironmentVariable("NEI_ENUM_NATIVE") == "1") EnumerateInstalled(new Catalog());
            else
            {
                VerifySpecificMaterials(temp.FullName);
                VerifyReorderedPattern(temp.FullName);
                var catalog = new Catalog();
                VerifyNativePatternIdentity(catalog, temp.FullName);
                Verify(catalog, New("RecipePatternLibrary", temp.FullName));
            }
        }
        finally
        {
            Locale.currentLang = oldLanguage;
            Recipes.recipes = oldRecipes;
            Item.GlobalItems = oldItems;
            ItemLootPool.pool = oldPool;
            temp.Delete(recursive: true);
        }
    }

    internal static void FastBill()
    {
        var previous = Recipes.recipes;
        var temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "nei-fast-" + Guid.NewGuid().ToString("N")));
        try
        {
            static RecipeItem Liquid(string id, float amount) => new(amount) { specific = true, specificId = id, isLiquid = true };
            static RecipeItem Solid(string id) => new(0) { specific = true, specificId = id, destroyItem = true };
            var source = new global::Recipe
            {
                index = 0, specialKnown = true,
                items = [Liquid("fixture_raw", 50), new RecipeItem(0) { quality = new CraftingQuality("fixture_heat", .1f), destroyItem = false }],
                result = new RecipeResult { id = "fixture_water", amount = 1, isLiquid = true, resultCondition = 50 }
            };
            var final = new global::Recipe
            {
                index = 1, specialKnown = true, items = [Liquid("fixture_water", 80), Solid("fixture_hide"), Solid("fixture_hide")],
                result = new RecipeResult { id = "fixture_leather", amount = 2, resultCondition = .8f }
            };
            Recipes.recipes = [source, final];
            var catalog = new Catalog();
            foreach (string id in new[] { "fixture_raw", "fixture_water" })
                catalog.RegisterItem(new CatalogItem(id, kind: CatalogItemKind.Liquid));
            catalog.RegisterItem(new CatalogItem("fixture_heat_tool", qualities: [new CraftingQuality("fixture_heat", 100)]));
            catalog.RegisterItem(new CatalogItem("fixture_hide"));
            catalog.RegisterItem(new CatalogItem("fixture_leather"));
            var library = New("RecipePatternLibrary", temp.FullName);
            var entries = Array.CreateInstance(PluginType("BookmarkChainBalanceEntry"), 2);
            foreach (var (index, key) in new[] { (0, "liquid:fixture_water"), (1, "item:fixture_leather") })
            {
                var recipe = catalog.GetRecipesProducing(key).Single();
                Check((bool)library.GetType().GetMethod("TrySave", Members)!.Invoke(library, [recipe, key, null])!, "Save " + key);
                entries.SetValue(New("BookmarkChainBalanceEntry", key, index == 0 ? 0 : 2, recipe, true, null), index);
            }
            var stock = new Dictionary<string, int>
            {
                ["liquid:fixture_raw"] = 150, ["liquid:fixture_water"] = 20, ["item:fixture_hide"] = 4, ["item:fixture_heat_tool"] = 1
            };
            var planner = PluginType("PatternOrderPlanner").GetMethods(Static).Single(m => m.Name == "Plan" && m.GetParameters().Length == 7);
            var build = PluginType("FastCraftBill").GetMethod("Build", Static)!;
            object? Bill(object plan, object route) => build.Invoke(null, [catalog, plan, route]);
            object Chain() => PluginType("BookmarkChainBalance").GetMethod("PlanCraft")!.Invoke(null, [catalog, entries, 1, false, stock, null, null])!;
            object?[] args = [catalog, library, "item:fixture_leather", 3, stock, null, null];
            var order = planner.Invoke(null, args)!;
            var chain = Chain();
            foreach (var (plan, route, count) in new[] { (order, args[5]!, 3), (chain, (object)entries, 4) })
            {
                var bill = Bill(plan, route);
                Check(bill != null, $"A complete two-step plan must settle. Steps={Rows(plan, "Steps").Length} missing={Rows(plan, "Missing").Length}");
                var liquids = Field<Dictionary<string, double>>(bill!, "Liquids");
                Check(liquids.Count == 2 && liquids["liquid:fixture_raw"] == 150 && liquids["liquid:fixture_water"] == 20,
                    "Only spend the stocked 20 mL of the intermediate and the three upstream draws, not their virtual output.");
                var preview = New("PlanPreviewModel", plan, null, true);
                var raw = Rows(preview, "Materials");
                Check(raw.Length == 4 && raw.All(r => Units(r, "Craft") == 0) &&
                    Units(raw.Single(r => Id(Prop<object>(r, "Amount")) == "liquid:fixture_water"), "Stored") == 20 &&
                    Rows(preview, "Nodes").Any(n => Id(Prop<object>(n, "Amount")) == "item:fixture_leather"),
                    "Fast review lists only the external bill while keeping intermediate operations in the tree.");
                var solids = Field<IEnumerable>(bill!, "Solids").Cast<object>().ToArray();
                Check(solids.Where(s => Field<RecipeItem>(s, "Slot").destroyItem).Sum(s => Field<int>(s, "Uses")) == 4 &&
                    Field<int>(solids.Single(s => !Field<RecipeItem>(s, "Slot").destroyItem), "Uses") == 3,
                    "Debit both hide slots and charge three uses of the same retained tool.");
                var product = Field<IEnumerable>(bill!, "Products").Cast<object>().Single();
                Check(Field<CatalogItem>(product, "Item").Id == "fixture_leather" && Field<int>(product, "Units") == count &&
                    Field<float>(product, "Condition") == .8f, "Only the requested final units, not spare water or overproduction, are delivered.");
                source.items[0].minimumCondition = 25;
                Check(Bill(plan, route) == null, "Reject stale upstream costs even if the final recipe is unchanged.");
                source.items[0].minimumCondition = 50;
            }
            stock["item:fixture_hide"] = 3;
            Check(Bill(Chain(), entries) == null, "A shortage in the final slot stops the whole chain before claiming raw liquid.");
            stock["item:fixture_hide"] = 4;
            stock.Remove("item:fixture_heat_tool");
            Check(Bill(Chain(), entries) == null, "Missing retained tools must stop settlement even when raw materials suffice.");
            args = [catalog, library, "liquid:fixture_water", 120, new Dictionary<string, int>
                { ["liquid:fixture_raw"] = 150, ["item:fixture_heat_tool"] = 1 }, null, null];
            var water = planner.Invoke(null, args)!;
            var output = Field<IEnumerable>(Bill(water, args[5]!)!, "Products").Cast<object>().Single();
            Check(Field<int>(output, "Units") == 120, "A 120 mL request is not three bottles, 150 mL or a full litre.");
            var totals = (IList)Prop<object>(water, "Inputs");
            totals.RemoveAt(0);
            Check(Bill(water, args[5]!) == null, "Dropping a required bill row cannot make a cheaper order valid.");

            static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Members)!.GetValue(target)!;
        }
        finally { Recipes.recipes = previous; temp.Delete(recursive: true); }
    }

    private static void VerifySpecificMaterials(string directory)
    {
        static RecipeItem Specific(string id, float cost = .3f) => new(cost)
            { specific = true, specificId = id, destroyItem = false };
        var previous = Recipes.recipes;
        try
        {
            // Tailoring recipes spend part of a scrap cube or fabric roll, not a whole object.
            Recipes.recipes = [new global::Recipe
            {
                index = 0, specialKnown = true, result = new RecipeResult { id = "fixture_pack", amount = 1 },
                items = [Specific("scrapcube"), Specific("fixture_roll"), Specific("fixture_kit"),
                    Specific("flimsyknife"), Specific("fixture_needle"), Specific("scrapcube", 0)]
            }];
            var catalog = new Catalog();
            catalog.RegisterItem(new CatalogItem("fixture_roll", categoryId: "utility",
                nativeItemInfo: new ItemInfo { combineable = true, destroyAtZeroCondition = true },
                qualities: [new CraftingQuality("rippable", 10)]));
            catalog.RegisterItem(new CatalogItem("fixture_kit", categoryId: "utility",
                nativeItemInfo: new ItemInfo { combineable = true, destroyAtZeroCondition = true }));
            catalog.RegisterItem(new CatalogItem("fixture_needle", kind: CatalogItemKind.Liquid, tags: ["material"]));
            catalog.RegisterItem(new CatalogItem("fixture_needle", kind: CatalogItemKind.Virtual, tags: ["material"]));
            var recipe = catalog.GetRecipesProducing("fixture_pack").Single();
            Check(recipe.Inputs.Take(2).All(i => i.IsConsumed && !i.IsCatalyst && i.MinimumCondition == .3f),
                "Specific tagged scrap and untagged fabric rolls with a 30% cost are materials, not tools.");
            Check(recipe.Inputs.Skip(2).All(i => i.IsCatalyst),
                "A sewing kit, knife, unknown solid and zero-cost retained item are not consumed materials.");
            Check(recipe.NativeRecipe!.items.All(i => !i.destroyItem), "Classification must not change the game's consumption flags.");

            var library = New("RecipePatternLibrary", Path.Combine(directory, "partial"));
            Check((bool)library.GetType().GetMethod("TrySave", Members)!.Invoke(library, [recipe, "item:fixture_pack", null])!,
                "Encode the recipe with a partially consumed roll.");
            var planner = PluginType("PatternOrderPlanner").GetMethods(Static).Single(m => m.Name == "Plan" && m.GetParameters().Length == 5);
            var partial = New("CraftStock");
            partial.GetType().GetMethod("AddSolid", Members)!.Invoke(partial, ["item:fixture_roll", .5f]);
            VerifyMissing(4, new Dictionary<string, int>(), 2);
            VerifyMissing(4, new Dictionary<string, int> { ["item:fixture_roll"] = 1 }, 1);
            VerifyMissing(3, partial, 1); // 50% covers just one 30% draw.
            VerifyMissing(10, new Dictionary<string, int>(), 4); // Three full rolls only cover nine draws.

            void VerifyMissing(int batches, object stock, int expected)
            {
                var entry = New("BookmarkChainBalanceEntry", "item:fixture_pack", batches, recipe, true, null);
                var entries = Array.CreateInstance(entry.GetType(), 1);
                entries.SetValue(entry, 0);
                var chain = PluginType("BookmarkChainBalance").GetMethod("PlanCraft")!.Invoke(null,
                    [catalog, entries, 0, false, stock, null, null])!;
                var order = planner.Invoke(null, [catalog, library, "item:fixture_pack", batches, stock])!;
                foreach (var plan in new[] { chain, order })
                {
                    var roll = Rows(plan, "Missing").Single(row => Id(row) == "item:fixture_roll");
                    Check(!Prop<bool>(roll, "IsCatalyst") && Prop<double>(roll, "Quantity") == expected,
                        $"Expected {expected} missing material rolls for {batches} draws in the chain and order.");
                }
            }
        }
        finally { Recipes.recipes = previous; }
    }

    private static void VerifyReorderedPattern(string directory)
    {
        const string product = "fixture_rucksack", output = "item:" + product;
        static global::Recipe Make(int index, int amount = 1) => new()
        {
            index = index, specialKnown = true, items = [], result = new RecipeResult { id = product, amount = amount }
        };

        var previous = Recipes.recipes;
        try
        {
            Recipes.recipes = [Make(224)];
            var original = new Catalog().GetRecipesProducing(output).Single();
            var library = new RecipePatternLibrary(directory);
            Check(library.TrySave(original, output, out string error), "Encode a mod recipe: " + error);
            string path = Path.Combine(directory, "patterns.json");
            var bytes = File.ReadAllBytes(path);

            Recipes.recipes = [Make(224, 2), Make(309)];
            var catalog = new Catalog();
            library = new RecipePatternLibrary(directory);
            Check(library.Reload(), "Read the saved pattern after restart.");
            var query = new OrderPatternQuery();
            var stock = new Dictionary<string, double>();
            IReadOnlyList<OrderPatternRow> Rows() => query.GetRows(catalog, library.Patterns, stock, "");
            var current = catalog.GetRecipesProducing(output).Single(r => r.Id == "native:309:" + product);
            Check(Rows().SingleOrDefault()?.Recipe == current && library.Resolve(output, catalog) == current,
                "The terminal and duplicate check must both recover the unchanged recipe at its new index.");

            Recipes.recipes = [Make(309, 2)];
            catalog.Refresh();
            Check(Rows().Count == 0, "The same output with a different yield must not inherit a pattern.");
            Recipes.recipes = [Make(308), Make(309)];
            catalog.Refresh();
            Check(Rows().Count == 0, "Ambiguous matches must not silently select a producer.");
            Recipes.recipes.Add(Make(224));
            catalog.Refresh();
            Check(Rows().Single().Recipe?.Id == original.Id && File.ReadAllBytes(path).SequenceEqual(bytes),
                "An exact match wins even when listed last, without rewriting the library.");
        }
        finally { Recipes.recipes = previous; }
    }

    private static void VerifyNativePatternIdentity(Catalog catalog, string directory)
    {
        const string output = "item:bikehelmet", id = "native:60:bikehelmet";
        const string savedSignature = "67074b094689dc6807960d11a06e6cd53b0893547b9573df4ab77508f76bdee9";
        var recipe = catalog.GetRecipesProducing(output).Single(r => r.Id == id);
        var pattern = new RecipePattern(output, recipe.Source, id, savedSignature);
        Check(new OrderPatternRow(pattern, 0, catalog, null).IsCraftable,
            "The saved bicycle helmet must no longer show as unavailable in the terminal.");

        string libraryPath = Path.Combine(directory, "patterns.json");
        File.WriteAllText(libraryPath, $$"""
            {"format":2,"patterns":[{"output":"{{output}}","source":"native","recipe":"{{id}}","signature":"{{savedSignature}}"}]}
            """);
        var library = New("RecipePatternLibrary", directory);
        Check((bool)library.GetType().GetMethod("Reload", Members)!.Invoke(library, null)!, "Read the saved helmet pattern.");
        var planner = PluginType("PatternOrderPlanner").GetMethods(Static).Single(m => m.Name == "Plan" && m.GetParameters().Length == 5);
        var plan = planner.Invoke(null, [catalog, library, output, 1, new Dictionary<string, int>()])!;
        Check(ReferenceEquals(Prop<Formula>(Rows(plan, "Steps").Single(), "Recipe"), recipe), "Plan the actual saved helmet formula.");
        Check(File.ReadAllText(libraryPath).Contains(savedSignature), "Resolving the legacy pattern must not rewrite it.");

        var legacyFormula = new Formula(id, recipe.CategoryId, recipe.Inputs, recipe.Outputs, recipe.MachineId);
        var classified = new RecipePattern(output, recipe.Source, id, RecipePattern.Fingerprint(legacyFormula));
        Check(classified.Resolve(catalog) == recipe, "Also read patterns saved with the former planning-based signature.");

        var saved = new RecipePatternLibrary(directory);
        Check(saved.TrySave(recipe, output, out string error), "Save a new stable native signature: " + error);
        saved = new RecipePatternLibrary(directory);
        Check(saved.Reload() && saved.Find(output) is { } && saved.Find(output)!.Resolve(catalog) == recipe,
            "The new signature round-trips without changing the file format.");
        var stable = saved.Find(output)!;
        var slot = recipe.Inputs.First(input => input is { QualityId: "nails", IsCatalyst: false });
        var expanded = new Catalog();
        expanded.RegisterItem(new CatalogItem("nei-test-strong-nailer", qualities: [new CraftingQuality(slot.QualityId, slot.Amount)]));
        var reclassified = expanded.GetRecipesProducing(output).Single(r => r.Id == id);
        Check(reclassified.Inputs.Any(input => input.QualityId == slot.QualityId && input.IsCatalyst) &&
            stable.Resolve(expanded) == reclassified && pattern.Resolve(expanded) == reclassified,
            "Reclassifying a quality input must not invalidate new or original native patterns.");

        var nativeSlot = recipe.NativeRecipe!.items.Single(item => item.quality?.id == slot.QualityId);
        bool destroy = nativeSlot.destroyItem;
        try
        {
            nativeSlot.destroyItem = !destroy;
            catalog.Refresh();
            Check(stable.Resolve(catalog) == null && pattern.Resolve(catalog) == null,
                "Actually changing the native retention flag invalidates the formula, even if planning classified it as consumed before.");
        }
        finally
        {
            nativeSlot.destroyItem = destroy;
            catalog.Refresh();
        }
    }

    private static void EnumerateInstalled(Catalog catalog)
    {
        string? directory = FindInstalledPatternDirectory();
        Check(directory != null, "Installed pattern library was not found for read-only enumeration.");
        object library = New("RecipePatternLibrary", directory!);
        Check((bool)library.GetType().GetMethod("Reload", Members)!.Invoke(library, null)!,
            "Installed pattern library could not be read: " + string.Join(" | ", Prop<IEnumerable>(library, "Issues").Cast<object>()));
        var planner = PluginType("PatternOrderPlanner").GetMethods(Static).Single(m => m.Name == "Plan" && m.GetParameters().Length == 5);
        var patterns = Prop<IEnumerable>(library, "Patterns").Cast<object>().ToArray();
        Console.WriteLine($"NATIVE PATTERN ENUMERATION count={patterns.Length} directory={directory}");
        foreach (var pattern in patterns)
        {
            string output = Prop<string>(pattern, "OutputId");
            object plan = planner.Invoke(null, [catalog, library, output, 1, new Dictionary<string, int>()])!;
            var hits = Rows(plan, "Missing").Where(row => Prop<bool>(row, "IsRequirement") &&
                Prop<bool>(row, "IsCatalyst") && Prop<double>(row, "Quantity") > 1).ToArray();
            if (hits.Length == 0) continue;
            Console.WriteLine($"NATIVE HIT output={output} missing={string.Join(", ", hits.Select(row => $"{Id(row)} x{Prop<double>(row, "Quantity"):R}"))}");
            foreach (object step in Rows(plan, "Steps"))
            {
                var recipe = Prop<Formula>(step, "Recipe");
                Console.WriteLine($"  STEP {recipe.Id} batches={Prop<int>(step, "Batches")}");
                foreach (object input in Rows(step, "Inputs"))
                    Console.WriteLine($"    INPUT {Id(input)} catalyst={Prop<bool>(input, "IsCatalyst")} requirement={Prop<bool>(input, "IsRequirement")} qty={Prop<double>(input, "Quantity"):R}");
            }
        }
    }

    private static string? FindInstalledPatternDirectory()
    {
        string? configured = Environment.GetEnvironmentVariable("NEI_NATIVE_PATTERN_DIR");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(Path.Combine(configured, "patterns.json"))) return configured;
        for (DirectoryInfo? current = new(AppContext.BaseDirectory); current != null; current = current.Parent)
        {
            string candidate = Path.Combine(current.FullName, "BepInEx", "plugins", "NotEnoughItems", "Patterns");
            if (File.Exists(Path.Combine(candidate, "patterns.json"))) return candidate;
        }
        return null;
    }

    private static void Verify(Catalog catalog, object library)
    {
        foreach (string item in new[] { "scrappanel", "scraptube", "lockpickingkit" })
        {
            var recipe = catalog.GetRecipesProducing(item).Single(r => r.IsNative && !r.IsRepair);
            var args = new object?[] { recipe, "item:" + item, null };
            Check((bool)library.GetType().GetMethod("TrySave", Members)!.Invoke(library, args)!, "Failed to encode " + recipe.Id + ": " + args[2]);
        }
        var stock = new Dictionary<string, int> { ["scrapcube"] = 2, ["plasticchunk"] = 1 };
        var planner = PluginType("PatternOrderPlanner").GetMethods(Static).Single(m => m.Name == "Plan" && m.GetParameters().Length == 5);
        object Plan() => planner.Invoke(null, [catalog, library, "item:lockpickingkit", 1, stock])!;
        object[] Materials(object plan) => Rows(New("PlanPreviewModel", plan, null), "Materials");
        object Amount(object row) => Prop<object>(row, "Amount");

        var noHammer = Plan();
        Check(Rows(noHammer, "Surplus").Any(a => Id(a) == "item:scraptube" && Prop<double>(a, "Quantity") == 1) &&
            Rows(noHammer, "Missing").Any(a => Prop<RecipeIngredient>(a, "Ingredient").QualityId == "hammering"),
            "The spare tube belongs to the material batch and cannot double as a hammer.");
        var hammering = catalog.GetRecipesProducing("lockpickingkit").Single(r => r.IsNative && !r.IsRepair)
            .Inputs.First(i => i.QualityId == "hammering");
        string hammer = catalog.GetMatchingItems(hammering).First(i => i.Id is not ("scraptube" or "scrappanel" or "scrapcube" or "lockpickingkit") &&
            !i.Qualities.Any(q => q.id == "cutting")).BrowseId;
        stock[hammer] = 1;
        var absent = Plan();
        var missing = Rows(absent, "Missing");
        Check(missing.Length == 1 && Id(missing[0]) == "quality:cutting:item:1" && Prop<double>(missing[0], "Quantity") == 1 &&
            Prop<RecipeIngredient>(missing[0], "Ingredient") is { IsCatalyst: true, QualityId: "cutting", Amount: 1 },
            "Native panels/tubes need cutting 1; the kit needs cutting 0.2. Request one stronger cutter, not two tools.");
        var materials = Materials(absent);
        var shortages = materials.Where(r => Units(r, "Missing") > 0).ToArray();
        Check(shortages.Length == 1 && Id(Amount(shortages[0])) == Id(missing[0]) && Units(shortages[0], "Missing") == 1,
            "The terminal material list must show the same single cutting shortage as the native order.");
        var window = RuntimeHelpers.GetUninitializedObject(PluginType("NeiWindow")); // Requirement titles do not need a live Unity window.
        string title = (string)window.GetType().GetMethod("TreeName", Members)!.Invoke(window, [Amount(shortages[0])])!;
        Check(title.EndsWith(" ≥ 1", StringComparison.Ordinal), "The shortage title must show the required cutting strength separately from copy count.");
        Check(materials.Any(r => Id(Amount(r)) == hammer && Prop<bool>(Amount(r), "IsCatalyst") && Units(r, "Stored") == 1),
            "Use the stored hammer instead of the planned tubes.");
        var book = New("BookmarkBook");
        var saved = PluginType("OrderShortageBookmarks").GetMethod("Sync", Static)!.Invoke(null, [book, "0", "item:lockpickingkit", 1, absent]);
        var entries = (IList)book.GetType().GetField("Entries", Members)!.GetValue(book)!;
        Check(saved!.ToString() == "Changed" && entries.Count == 2 &&
            Prop<string>(entries[0]!, "Id") == "item:lockpickingkit" &&
            Prop<string>(entries[1]!, "Id") == "quality:cutting:item:1" && Prop<bool>(entries[1]!, "IsRequirement"),
            "Bookmark the target first and the single cutting requirement without picking an arbitrary knife.");

        stock["flimsyknife"] = 1;
        var carried = Plan();
        Check(Rows(carried, "Missing").Length == 0 && Rows(carried, "Diagnostics").Length == 0 && Rows(carried, "Steps").Length == 3,
            "Adding only one native flimsy knife must unblock the original three recipes without a tool-making step.");
        object?[] argsWithRoute = [catalog, library, "item:lockpickingkit", 1, stock, null, null];
        var nativePlan = PluginType("PatternOrderPlanner").GetMethods(Static).Single(m => m.Name == "Plan" && m.GetParameters().Length == 7)
            .Invoke(null, argsWithRoute)!;
        Check(PluginType("FastCraftBill").GetMethod("Build", Static)!.Invoke(null, [catalog, nativePlan, argsWithRoute[5]]) != null,
            "The installed panel, tube and kit recipes must reconcile into a single physical bill with one shared knife.");
        var knife = Materials(carried).Single(r => Id(Amount(r)) == "item:flimsyknife");
        Check(Prop<bool>(Amount(knife), "IsCatalyst") && Units(knife, "Stored") == 1 && Units(knife, "Craft") == 0 && Units(knife, "Missing") == 0,
            "The same knife supplies the cutting slots at both strengths and is billed once.");

        VerifyNailsMaterial(catalog);
        VerifyConditionCosts(catalog);
    }

    private static void VerifyConditionCosts(Catalog catalog)
    {
        var cleaver = catalog.GetRecipesProducing("crudecleaver").First(r => r.IsNative && !r.IsRepair);
        var nails = cleaver.Inputs.Single(i => i.QualityId == "nails");
        var hammer = cleaver.Inputs.Single(i => i.QualityId == "hammering");
        var nailRecipe = catalog.GetRecipesProducing("nails").First(r => r.IsNative && !r.IsRepair);
        object Entry(string id, int batches, params RecipeIngredient[] slots) =>
            New("BookmarkChainBalanceEntry", id, batches, new Formula(id, "test", slots, [new RecipeOutput(id)]), true, null);
        object Plan(Dictionary<string, int> stock, params object[] entries)
        {
            var route = Array.CreateInstance(PluginType("BookmarkChainBalanceEntry"), entries.Length);
            entries.CopyTo(route, 0);
            return PluginType("BookmarkChainBalance").GetMethod("PlanCraft")!.Invoke(null,
                [catalog, route, null, false, stock, null, null])!;
        }
        double Missing(object plan) => Rows(plan, "Missing").Sum(row => Prop<double>(row, "Quantity"));
        double Required(object plan) => Prop<double>(Rows(plan, "Inputs").Single(), "Quantity");

        Check(Missing(Plan([], Entry("one", 5, nails))) == 1 && Missing(Plan([], Entry("two", 6, nails))) == 2,
            "Five nail uses consume one full stack, not five stacks or an unlimited tool.");
        var half = catalog.GetRecipesProducing("climbingrope").SelectMany(r => r.Inputs)
            .First(i => i.QualityId == "nails" && i.Amount == .5f);
        Check(Missing(Plan([], Entry("half", 2, half), Entry("full", 4, nails))) == 1 &&
            Missing(Plan([], Entry("double", 2, nails, nails))) == 1,
            "Unselected nails at different strengths and duplicate slots share a stack before rounding.");
        var partial = (Dictionary<string, int>)New("CraftStock");
        partial.GetType().GetMethod("AddSolid", Members)!.Invoke(partial, ["item:nails", .4f]);
        var enough = Plan(partial, Entry("left", 1, nails), Entry("right", 1, nails));
        Check(Missing(enough) == 0 && Required(enough) == 1 &&
            Rows(enough, "Steps").All(s => Prop<double>(Rows(s, "Inputs").Single(), "AvailableQuantity") == 1),
            "Both consumers share the same partly used stack.");
        var shortPlan = Plan(partial, Entry("left", 2, nails), Entry("right", 1, nails));
        Check(Required(shortPlan) == 2 && Missing(shortPlan) == 1 && Missing(Plan(partial, Entry("again", 2, nails))) == 0,
            "Only the next stack is missing; planning does not mutate inventory.");
        var upstream = Plan(partial, Entry("use", 12, nails), New("BookmarkChainBalanceEntry", "nails", 1, nailRecipe, true, null));
        var steps = Rows(upstream, "Steps");
        var used = Rows(steps.Single(s => Prop<Formula>(s, "Recipe").Id == "use"), "Inputs").Single();
        Check(Prop<int>(steps.Single(s => Prop<Formula>(s, "Recipe") == nailRecipe), "Batches") == 1 &&
            Prop<double>(used, "Quantity") == 3 && Prop<double>(used, "PlannedSupply") == 2,
            "The remaining ten uses need exactly one two-stack nails batch.");

        var tool = catalog.GetMatchingItems(hammer).First(i => i.NativeItemInfo?.destroyAtZeroCondition == true &&
            i.Qualities.Any(q => q.id == "hammering" && q.amount == 5));
        var worn = Plan(new() { [tool.BrowseId] = 1 }, Entry("a", 3, hammer), Entry("b", 8, hammer));
        var status = PluginType("BookmarkChainStatus").GetMethod("Analyze", Static)!.Invoke(null, [worn])!;
        var shortage = Rows(Rows(status, "Bottlenecks").Single(), "DirectShortages").Single();
        Check(Required(worn) == 3 && Missing(worn) == 2 && Prop<bool>(shortage, "IsCatalyst") && Prop<double>(shortage, "Shortage") == 2,
            "Wear is shared across steps; the tool bill and step status must include both replacements.");
        var provider = new RecipeIngredient("hammer", isCatalyst: true, minimumCondition: .5f);
        Check(Missing(Plan([], Entry("plain", 30, provider))) == 1,
            "A provider minimum condition alone does not imply a durability cost.");
        var wear = new RecipeIngredient("file", isCatalyst: true, minimumCondition: .6f).WithOverlay(new(-20, conditionCost: .2f));
        Check(Missing(Plan([], Entry("wear", 3, wear))) == 1 && Missing(Plan([], Entry("wear", 4, wear))) == 2,
            "A 60% minimum permits three 20% draws from one full tool.");
        Check(Missing(Plan([], Entry("first", 1, wear), Entry("second", 2, wear))) == 1,
            "One draw leaves 80% actual condition for subsequent steps, even with a 60% minimum.");
        Check(Missing(Plan([], Entry("gate", 30, wear.WithOverlay(new(conditionCost: 0))))) == 1 &&
            Missing(Plan([], Entry("gate", 30, nails.WithOverlay(new(0))))) == 1,
            "Explicit zero takes precedence over a negative delta and a check-only native material is retained.");
        var original = Recipes.recipes;
        try
        {
            Recipes.recipes = [new global::Recipe { index = 0, items = [new RecipeItem(.2f)
                { specific = true, specificId = "file", destroyItem = false }], result = new RecipeResult { id = "plate", amount = 1 } }];
            var file = new Catalog().GetRecipesProducing("plate").Single().Inputs.Single();
            Check(Missing(Plan([], Entry("large", 1_000_000, file))) == 200_000,
                "Specific native costs use the condition field without accumulating float error or expanding every batch.");
            var toolRecipe = new Formula("file", "test", [], [new RecipeOutput("file", condition: .4f)]);
            var result = Plan([], Entry("plates", 4, file), New("BookmarkChainBalanceEntry", "file", 1, toolRecipe, true, null));
            Check(Prop<int>(Rows(result, "Steps").First(), "Batches") == 2 && Required(result) == 2 && Missing(result) == 0,
                "Upstream tool yields contribute their produced condition, not a full copy each.");
        }
        finally { Recipes.recipes = original; }
    }

    // The game marks the nails quality input destroyItem=false so the stack loses condition
    // instead of vanishing at once. NEI still bills it as a consumed material so a missing
    // stack appears in the raw-material and shortage lists instead of the retained-tools list.
    private static void VerifyNailsMaterial(Catalog catalog)
    {
        Formula target = catalog.GetRecipesProducing("crudecleaver").First(r => r.IsNative && !r.IsRepair);
        var nails = target.Inputs.Single(input => input.QualityId == "nails");
        Check(nails is { MatchesAny: true, IsCatalyst: false, IsConsumed: true },
            "The native nails quality must stay a consumed material, not a retained tool.");
        Check(target.Inputs.Single(input => input.QualityId == "hammering").IsCatalyst,
            "The native hammering quality must remain a retained tool.");

        var entryType = PluginType("BookmarkChainBalanceEntry");
        var entries = Array.CreateInstance(entryType, 1);
        entries.SetValue(New("BookmarkChainBalanceEntry", "item:crudecleaver", 1, target, true, null), 0);
        object plan = PluginType("BookmarkChainBalance").GetMethod("PlanCraft")!.Invoke(null,
            [catalog, entries, 0, false, new Dictionary<string, int>(), null, null])!;
        var nailsBill = Rows(plan, "Inputs").Single(row =>
            Prop<RecipeIngredient>(row, "Ingredient") is { QualityId: "nails" });
        Check(!Prop<bool>(nailsBill, "IsCatalyst"), "Missing nails must appear in the raw-material bill.");
        Check(Rows(plan, "Missing").Any(row => Prop<RecipeIngredient>(row, "Ingredient") is { QualityId: "nails" }),
            "Missing nails must be reported as a shortage.");
    }
}
