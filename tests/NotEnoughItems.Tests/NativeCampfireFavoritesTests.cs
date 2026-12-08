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
        var routeForSession = Plugin("BookmarkCrafting").GetMethod("RouteForSession", Static)!;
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
            Check(ReferenceEquals(routeForSession.Invoke(null, [route, true]), route), "Offline execution must receive the approved route.");
            var online = ((IEnumerable)routeForSession.Invoke(null, [route, false])!).Cast<object>();
            Check(online.All(e => Prop<IReadOnlyDictionary<int, string>?>(e, "PreferredIngredients") == null),
                "Together must not inherit any of the approved offline slot pins.");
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
    }
}
