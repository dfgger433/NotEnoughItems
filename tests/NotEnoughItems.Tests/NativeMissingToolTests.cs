using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using NotEnoughItems;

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
            Verify(new Catalog(), New("RecipePatternLibrary", temp.FullName));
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
        Check(materials.Any(r => Id(Amount(r)) == "item:scraptube" && Prop<bool>(Amount(r), "IsCatalyst") && Units(r, "Craft") == 1),
            "One tube from the two-tube batch is consumed; the spare satisfies the separate hammering 0.2 slot.");
        var book = New("BookmarkBook");
        var saved = PluginType("OrderShortageBookmarks").GetMethod("Sync", Static)!.Invoke(null, [book, "0", "item:lockpickingkit", 1, absent]);
        Check(saved!.ToString() == "NoShortages" && ((IList)book.GetType().GetField("Entries", Members)!.GetValue(book)!).Count == 0,
            "A generic missing cutter must not create a shopping bookmark for an arbitrary knife.");

        stock["flimsyknife"] = 1;
        var carried = Plan();
        Check(Rows(carried, "Missing").Length == 0 && Rows(carried, "Diagnostics").Length == 0 && Rows(carried, "Steps").Length == 3,
            "Adding only one native flimsy knife must unblock the original three recipes without a tool-making step.");
        var knife = Materials(carried).Single(r => Id(Amount(r)) == "item:flimsyknife");
        Check(Prop<bool>(Amount(knife), "IsCatalyst") && Units(knife, "Stored") == 1 && Units(knife, "Craft") == 0 && Units(knife, "Missing") == 0,
            "The same knife supplies the cutting slots at both strengths and is billed once.");
    }
}
