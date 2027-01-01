using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class NativeCampfireFavoritesTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const string Fire = "item:campfire", Board = "item:woodpanel", Stick = "item:stick";
    private static Type Plugin(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static T Prop<T>(object row, string key) => (T)row.GetType().GetProperty(key, Instance)!.GetValue(row)!;
    private static object[] Rows(object result, string key) => Prop<IEnumerable>(result, key).Cast<object>().ToArray();
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    internal static void Run()
    {
        var items = Item.GlobalItems; var pool = ItemLootPool.pool;
        var recipes = Recipes.recipes; var language = Locale.currentLang;
        var temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "nei-native-campfire-" + Guid.NewGuid().ToString("N")));
        try
        {
            Locale.currentLang = new Language(); // No Unity PlayerPrefs access in the test runner.
            Item.SetupItems();
            Recipes.SetUpRecipes();
            Verify(new Catalog(), Activator.CreateInstance(Plugin("RecipePatternLibrary"), Instance, null, [temp.FullName], null)!);
        }
        finally
        {
            Locale.currentLang = language; Recipes.recipes = recipes;
            Item.GlobalItems = items; ItemLootPool.pool = pool;
            temp.Delete(recursive: true);
        }
    }

    private static void Verify(Catalog catalog, object library)
    {
        Formula Encode(string id)
        {
            var recipe = catalog.GetRecipesProducing(id).Single(r => r.IsNative && !r.IsRepair);
            object?[] args = [recipe, id, null];
            Check((bool)library.GetType().GetMethod("TrySave", Instance)!.Invoke(library, args)!, "Cannot encode " + id + ": " + args[2]);
            return recipe;
        }
        var fire = Encode(Fire); var boards = Encode(Board);
        Check(fire.Inputs.Count == 4 && fire.Inputs[0] is { QualityId: "firestarter", IsCatalyst: true, MinimumCondition: .01f } &&
            fire.Inputs.Skip(1).All(i => i is { QualityId: "flammable", MatchesAny: true, Amount: 1, IsConsumed: true }),
            "Native campfire needs one retained firestarter followed by three independent flammable slots.");
        Check(catalog.TryGetItem(Board, out var board) && catalog.TryGetItem(Stick, out var stick) &&
            fire.Inputs.Skip(1).All(i => i.Matches(board) && i.Matches(stick)) && boards.Outputs.Single().Amount == 5,
            "Both real wood types must match all three fuel slots; a native panel batch yields five.");
        var methods = Plugin("PatternOrderPlanner").GetMethods(Static).Where(m => m.Name == "Plan").ToArray();
        var fast = Plugin("FastCraftBill").GetMethod("Build", Static)!;
        object[] Plan(int quantity, Dictionary<string, int> stock, bool favorite, out object plan)
        {
            object?[] args = favorite ? [catalog, library, Fire, quantity, stock, null, null, new[] { Board }] :
                [catalog, library, Fire, quantity, stock, null, null];
            plan = methods.Single(m => m.GetParameters().Length == args.Length).Invoke(null, args)!;
            var missing = Rows(plan, "Missing");
            var diagnostics = Rows(plan, "Diagnostics");
            Check(missing.Length == 0 && diagnostics.Length == 0,
                $"The {quantity}-fire order has an eligible allocation. Missing: {string.Join(", ", missing.Select(s => $"{Prop<string>(s, "ItemId")} × {Prop<double>(s, "Quantity")}"))}; " +
                $"diagnostics: {string.Join(", ", diagnostics.Select(d => $"{Prop<object>(d, "Code")}: {Prop<string>(d, "ItemId")}"))}.");
            var route = args[5]!;
            Check(fast.Invoke(null, [catalog, plan, route]) != null,
                "The fast bill must preserve stocked, upstream and mixed fuel choices for every campfire order.");
            foreach (var step in Rows(plan, "Steps"))
            {
                var approved = ((IEnumerable)route).Cast<object>().ElementAt(Prop<int>(step, "EntryIndex"));
                var pins = Prop<IReadOnlyDictionary<int, string>>(approved, "PreferredIngredients");
                var selected = (IReadOnlyDictionary<int, string>?)Plugin("BookmarkCrafting").GetMethod("BatchPins", Static)!
                    .Invoke(null, [step, approved]);
                Check(pins.All(pair => selected![pair.Key] == pair.Value), "Together and offline batches keep the approved slot choices.");
            }
            return ((IEnumerable)route).Cast<object>().ToArray();
        }
        string[][] Fuels(object plan, object[] route)
        {
            var batches = new List<string[]>();
            foreach (var step in Rows(plan, "Steps").Where(s => Prop<Formula>(s, "Recipe") == fire))
            {
                var entry = route[Prop<int>(step, "EntryIndex")];
                var pins = Prop<IReadOnlyDictionary<int, string>>(entry, "PreferredIngredients");
                Check(Prop<Formula>(entry, "Recipe") == fire && pins[0] == "item:lighter", "Fuel pins must not replace the retained igniter.");
                var fuel = new[] { pins[1], pins[2], pins[3] };
                var displayed = Rows(step, "Inputs").OrderBy(s => Prop<int>(s, "IngredientIndex")).Skip(1).Select(s => Prop<string>(s, "ItemId"));
                Check(displayed.SequenceEqual(fuel), "Approved fuel slots must exactly match the offline execution pins.");
                for (int i = 0; i < Prop<int>(step, "Batches"); i++) batches.Add(fuel);
            }
            return batches.ToArray();
        }

        var craftable = new Dictionary<string, int> { ["woodcube"] = 1, ["flimsyknife"] = 1, ["lighter"] = 1, [Stick] = 3 };
        var route = Plan(1, craftable, false, out var plan);
        Check(Rows(plan, "Steps").Length == 1 && Fuels(plan, route).Single().All(id => id == Stick),
            "The unpreferred control has enough sticks and must not run the board pattern.");
        route = Plan(1, craftable, true, out plan);
        Check(Rows(plan, "Steps").Select(s => Prop<Formula>(s, "Recipe")).SequenceEqual([boards, fire]) &&
            Fuels(plan, route).Single().All(id => id == Board) && Rows(plan, "Surplus").Any(s =>
                Prop<string>(s, "ItemId") == Board && Prop<double>(s, "Quantity") == 2),
            "Make one five-panel batch first, use three panels for the fire, leave two, and preserve the sticks.");

        var fallback = new Dictionary<string, int> { [Board] = 2, [Stick] = 4, ["lighter"] = 1 };
        route = Plan(1, fallback, true, out plan);
        Check(Rows(plan, "Steps").Length == 1 && Fuels(plan, route).Single().SequenceEqual([Board, Board, Stick]),
            "An encoded panel pattern with no feedstock must not displace two real panels plus one stick.");
        var uneven = new Dictionary<string, int> { [Board] = 5, [Stick] = 1, ["lighter"] = 1 };
        route = Plan(2, uneven, true, out plan);
        var mixed = Fuels(plan, route);
        Check(mixed.Length == 2 && mixed.SelectMany(batch => batch).Count(id => id == Board) == 5 &&
            mixed.SelectMany(batch => batch).Count(id => id == Stick) == 1,
            "Five panels and one stick must cover two fires; repeating one pin map cannot represent this allocation.");
        var entry = Activator.CreateInstance(Plugin("BookmarkChainBalanceEntry"), [Fire, 2, fire, true, null])!;
        var entries = Array.CreateInstance(entry.GetType(), 1);
        entries.SetValue(entry, 0);
        var chain = Plugin("BookmarkChainBalance").GetMethod("PlanCraft")!.Invoke(null,
            [catalog, entries, 0, false, uneven, new[] { Board }, null])!;
        var bill = fast.Invoke(null, [catalog, chain, entries])!;
        var claims = ((IEnumerable)bill.GetType().GetField("Solids", Instance)!.GetValue(bill)!).Cast<object>();
        int Claimed(string key) => claims.Where(c => ((CatalogItem)c.GetType().GetField("Item", Instance)!.GetValue(c)!).BrowseId == key)
            .Sum(c => (int)c.GetType().GetField("Uses", Instance)!.GetValue(c)!);
        Check(Claimed(Board) == 5 && Claimed(Stick) == 1 && Claimed("item:lighter") == 2,
            "The bookmark's second fuel run must not be charged as another three boards or a second lighter.");
        var fireStep = Rows(chain, "Steps").Single();
        var crafting = Plugin("BookmarkCrafting");
        var first = (IReadOnlyDictionary<int, string>)crafting.GetMethod("BatchPins", Static)!.Invoke(null, [fireStep, entry])!;
        var changes = (Dictionary<int, Dictionary<int, string>>)crafting.GetMethod("PinChanges", Static)!
            .Invoke(null, [fireStep, entry, first])!;
        Check(Rows(chain, "Missing").Length == 0 && changes.Count == 1 && first[0] == "item:lighter" &&
            changes[1][0] == first[0] && first.Values.Count(id => id == Board) == 3 &&
            changes[1].Values.Count(id => id == Board) == 2 && changes[1].Values.Count(id => id == Stick) == 1,
            "Bookmark crafting must hand both execution paths fresh pins only at the second fire, keeping the lighter.");
        VerifyDressingSupply(catalog, library, Encode("item:rippeddressing"), Encode("item:canvas"));
        VerifyQualityOrders(catalog, library);
    }

    private static void VerifyQualityOrders(Catalog catalog, object library)
    {
        var nails = catalog.GetRecipesProducing("crudecleaver").First(r => r.IsNative && !r.IsRepair)
            .Inputs.Single(i => i.QualityId == "nails");
        var half = catalog.GetRecipesProducing("climbingrope").SelectMany(r => r.Inputs)
            .First(i => i.QualityId == "nails" && i.Amount == .5f);
        void Encode(string id, params RecipeIngredient[] inputs)
        {
            var recipe = new Formula(id, "test", inputs, [new(id)]);
            catalog.RegisterRecipe(recipe);
            Check((bool)library.GetType().GetMethod("TrySave", Instance)!.Invoke(library, [recipe, "item:" + id, null])!, "Encode " + id);
        }
        var planner = Plugin("PatternOrderPlanner").GetMethods(Static).Single(m => m.Name == "Plan" && m.GetParameters().Length == 9);
        object Plan(string goal, int count, Dictionary<string, int> stock, params string[] favorites)
        {
            object?[] args = [catalog, library, goal, count, stock, null, null, favorites, (Func<Formula, bool>)(_ => true)];
            var plan = planner.Invoke(null, args)!;
            var route = ((IEnumerable)args[5]!).Cast<object>().ToArray();
            foreach (var step in Rows(plan, "Steps"))
            {
                var entry = route[Prop<int>(step, "EntryIndex")];
                var pins = (IReadOnlyDictionary<int, string>?)Plugin("BookmarkCrafting").GetMethod("BatchPins", Static)!.Invoke(null, [step, entry]);
                foreach (var input in Rows(step, "Inputs").Where(i => Prop<RecipeIngredient>(i, "Ingredient").MatchesAny && !Prop<bool>(i, "IsRequirement")))
                    Check(pins![Prop<int>(input, "IngredientIndex")] == Prop<string>(input, "ItemId"), "Offline batches must use the approved sample.");
            }
            return plan;
        }
        static double Units(object plan, string key) => Rows(plan, key).Sum(i => Prop<double>(i, "Quantity"));
        static bool Ready(object plan) => Rows(plan, "Missing").Length == 0 && Rows(plan, "Diagnostics").Length == 0;
        Encode("nail-test", nails);
        Encode("paired-nails", nails, half);
        Check(Units(Plan("nail-test", 5, []), "ExternalShortages") == 1 && Units(Plan("nail-test", 6, []), "Missing") == 2,
            "Five native nail draws cost one missing stack; the sixth needs a second stack.");
        var paired = Plan("paired-nails", 3, []);
        Check(Units(paired, "ExternalShortages") == 1, "Compatible missing nail slots share a stack before rounding.");
        var partial = (Dictionary<string, int>)Activator.CreateInstance(Plugin("CraftStock"), nonPublic: true)!;
        partial.GetType().GetMethod("AddSolid", Instance)!.Invoke(partial, ["item:nails", .4f]);
        Check(Ready(Plan("nail-test", 2, partial)) && Units(Plan("nail-test", 3, partial), "Missing") == 1,
            "A 40% stack has two uses and each preview starts from the same stock.");

        const string favorite = "item:z-fasteners";
        catalog.RegisterItem(new CatalogItem("z-fasteners", qualities: [new CraftingQuality("nails", 5),
            new CraftingQuality("test-binding", 10), new CraftingQuality("test-grip", 5)]));
        var binding = new RecipeIngredient("", qualityId: "test-binding");
        typeof(RecipeIngredient).GetProperty("NativeWear", Instance)!.SetValue(binding, true);
        var grip = new RecipeIngredient("", qualityId: "test-grip").WithOverlay(new(conditionCost: .2f));
        Encode("only-supplier", binding, grip);
        var unique = Plan("only-supplier", 3, []);
        Check(Units(unique, "ExternalShortages") == 1 && Prop<bool>(Rows(unique, "Missing").Single(), "IsRequirement") &&
            Units(Plan("only-supplier", 4, []), "ExternalShortages") == 2,
            "Two unbound qualities with one common supplier share the missing copy, not an unlimited supply or a fake pin.");
        Encode("bind-test", binding);
        Encode("shared-test", new RecipeIngredient("bind-test", 4), nails, nails, nails);
        Encode("over-test", new RecipeIngredient("bind-test", 5), nails, nails, nails, nails);
        var stocked = new Dictionary<string, int> { [favorite] = 1, ["item:nails"] = 8 };
        var tool = new RecipeIngredient("", isCatalyst: true, qualityId: "test-binding").WithOverlay(new(conditionCost: .1f));
        Encode("mixed-roles", nails, tool);
        var roles = Plan("mixed-roles", 3, stocked, favorite);
        var noStock = Plan("mixed-roles", 3, [], favorite);
        Check(Ready(roles) && Units(roles, "Inputs") == 1 && Units(noStock, "Missing") == 1 && Units(noStock, "ExternalShortages") == 1,
            "One copy can serve material and tool qualities without being charged to both rows.");
        var one = Plan("shared-test", 1, stocked, favorite);
        Check(Ready(one) && Units(one, "Inputs") == 1 && Prop<string>(Rows(one, "Inputs").Single(), "ItemId") == favorite,
            "Four tenths and three fifths across qualities, slots and steps use only the favorite, once.");
        var more = Plan("over-test", 1, new() { [favorite] = 1 }, favorite);
        Check(Units(more, "Inputs") == 2 && Units(more, "ExternalShortages") == 1,
            "After the shared pool is exhausted, only one additional favorite is missing.");
        var mixed = Plan("nail-test", 6, stocked, favorite);
        Check(Ready(mixed) && Units(mixed, "Inputs") == 2 && Rows(mixed, "Steps").Select(s => Prop<int>(s, "Batches")).SequenceEqual([5, 1]) &&
            Prop<string>(Rows(Rows(mixed, "Steps")[0], "Inputs").Single(), "ItemId") == favorite,
            "Use all five draws from the favorite before switching to the plentiful alternative.");
        Encode("nails", new RecipeIngredient("absent"));
        var unavailable = Plan("nail-test", 5, [], favorite);
        Check(Units(unavailable, "ExternalShortages") == 1 && Prop<string>(Rows(unavailable, "Missing").Single(), "ItemId") == favorite,
            "When nothing can run, shop for one unencoded favorite rather than an unfunded alternative's inputs.");
        var made = Plan("nail-test", 5, new() { ["absent"] = 1 }, favorite);
        Check(Ready(made) && Units(made, "Inputs") == 1 && Rows(made, "Steps").Length == 2,
            "A feasible substitute needs just one upstream stack and no external charge for the intermediate.");
    }

    private static void VerifyDressingSupply(Catalog catalog, object library, Formula dressing, Formula canvas)
    {
        const string cloth = "item:canvas", bandage = "item:rippeddressing";
        var pair = new Formula("pair", "test", [new(bandage), new(bandage)], [new("pair")]);
        catalog.RegisterRecipe(pair);
        Check((bool)library.GetType().GetMethod("TrySave", Instance)!.Invoke(library, [pair, "item:pair", null])!, "Encode two dressing branches.");
        var planner = Plugin("PatternOrderPlanner").GetMethods(Static).Single(m => m.Name == "Plan" && m.GetParameters().Length == 8);
        object Plan(string result, int count, int sheets, int leaves)
        {
            var stock = new Dictionary<string, int> { [cloth] = sheets, ["item:foliage"] = leaves };
            return planner.Invoke(null, [catalog, library, result, count, stock, null, null, new[] { cloth, "item:foliage" }])!;
        }
        foreach (var (target, count) in new[] { (bandage, 2), ("item:pair", 1) })
        {
            var empty = Plan(target, count, 0, 0);
            var book = Activator.CreateInstance(Plugin("BookmarkBook"), nonPublic: true)!;
            Plugin("OrderShortageBookmarks").GetMethod("Sync", Static)!.Invoke(null, [book, "0", target, count, empty]);
            var entries = ((IEnumerable)book.GetType().GetField("Entries", Instance)!.GetValue(book)!).Cast<object>().ToArray();
            Check(entries.Length == 2 && Prop<string>(entries[1], "Id") == "item:foliage",
                "Two tears need six leaves on one shortage bookmark, without a second fabric type.");
            int leaves = (int)entries[1].GetType().GetField("Quantity", Instance)!.GetValue(entries[1])!;
            Check(leaves == 6, $"Expected six leaves for two canvas batches, got {leaves}.");
            var restocked = Plan(target, count, 0, leaves);
            Check(Rows(restocked, "Missing").Length == 0 && Rows(restocked, "Diagnostics").Length == 0 &&
                Rows(restocked, "Steps").Where(s => Prop<Formula>(s, "Recipe").Id == canvas.Id).Sum(s => Prop<int>(s, "Batches")) == 2,
                "Restocking exactly the bookmarked bill funds the favorite route, including both canvas batches.");
            var shortPlan = Plan(target, count, 1, 0);
            Check(Rows(shortPlan, "Missing").Length > 0, "A single canvas cannot be torn twice, even across separate suborders.");
            var ready = Plan(target, count, 1, 3);
            var steps = Rows(ready, "Steps");
            Check(Rows(ready, "Missing").Length == 0 && Rows(ready, "Diagnostics").Length == 0 &&
                steps.Where(s => Prop<Formula>(s, "Recipe").Id == canvas.Id).Sum(s => Prop<int>(s, "Batches")) == 1 &&
                steps.Where(s => Prop<Formula>(s, "Recipe").Id == dressing.Id).Sum(s => Prop<int>(s, "Batches")) == 2 &&
                steps.Where(s => Prop<Formula>(s, "Recipe").Id == dressing.Id).All(s => Prop<string>(Rows(s, "Inputs").Single(), "ItemId") == cloth),
                $"The second tear needs a fresh favorite canvas. Target={target}, steps={string.Join(", ", steps.Select(s => Prop<Formula>(s, "Recipe").Id))}, missing={string.Join(", ", Rows(ready, "Missing").Select(m => Prop<string>(m, "ItemId")))}.");
        }
    }
}
