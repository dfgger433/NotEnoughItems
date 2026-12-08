using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using NotEnoughItems;
using UnityEngine;
using Formula = NotEnoughItems.Recipe;

internal static class MiddleOrderTests
{
    internal static void Run()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var assembly = typeof(Catalog).Assembly;
        var type = assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var pluginType = assembly.GetType("NotEnoughItems.Plugin", true)!;
        var plugin = RuntimeHelpers.GetUninitializedObject(pluginType);
        pluginType.GetField("_active", flags)!.SetValue(plugin, Enum.Parse(pluginType.GetField("_active", flags)!.FieldType, "Inventory"));
        string root = Path.Combine(AppContext.BaseDirectory, "nei-middle-order-" + Guid.NewGuid().ToString("N"));
        var config = new BepInEx.Configuration.ConfigFile(Path.Combine(root, "test.cfg"), false) { SaveOnConfigSet = false };
        var window = Activator.CreateInstance(type, flags, null, [plugin, config], null)!;
        object? Call(string name, params object?[] args) => type.GetMethod(name, flags)!.Invoke(window, args);
        FieldInfo Field(string name) => type.GetField(name, flags)!;
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("shared"));
        catalog.RegisterItem(new CatalogItem("shared", kind: CatalogItemKind.Liquid));
        var bulk = new Formula("bulk", "test", [], [new RecipeOutput("bulk", 2)]);
        catalog.RegisterRecipe(bulk);
        Field("_catalog").SetValue(window, catalog);
        var libraryType = Field("_orderPatterns").FieldType;
        var library = Activator.CreateInstance(libraryType, flags, null, [root], null)!;
        Field("_orderPatterns").SetValue(window, library);
        try
        {
            foreach (var id in new[] { "item:shared", "liquid:shared", "item:bulk", "virtual:provider" })
                Check((string?)Call("ConcreteOrderProduct", id) == id, "Keep exact solid, liquid or provider output: " + id);
            foreach (var id in new[] { "", "item:", "liquid:  ", "recipe/provider/foo", "quality:cloth:item:1", "tag:metal", "unknown" })
                Check(Call("ConcreteOrderProduct", id) == null, "No order for an empty, operation or generic target: " + id);

            Check((bool)Call("CanChooseOrderRecipe", "item:bulk")! && !(bool)Call("CanChooseOrderRecipe", "liquid:shared")!,
                "A missing pattern is distinct from a missing producer.");
            Check(!(bool)Call("BeginOrderDraft", "item:bulk")! && (string?)Field("_awaitingOrderPattern").GetValue(window) == "item:bulk" &&
                (string?)Field("_item").GetValue(window) == "item:bulk" && (bool)Field("_open").GetValue(window)! &&
                !(bool)Field("_usage").GetValue(window)! && Field("_orderProduct").GetValue(window) == null &&
                (!Directory.Exists(root) || Directory.GetFiles(root, "*.json").Length == 0),
                "An unencoded item opens production lookup without even writing a single-producer pattern.");
            Check((bool)libraryType.GetMethod("TrySave", flags)!.Invoke(library, [bulk, "item:bulk", null])!, "Create one explicitly encoded fixture.");
            var file = Directory.GetFiles(root, "*.json").Single();
            string saved = File.ReadAllText(file);
            Call("OpenMiddleOrder", "item:bulk"); // From the recipe inspector with order mode off.
            Check((bool)Field("_orderMode").GetValue(window)! && !(bool)Field("_open").GetValue(window)! &&
                Field("_orderPage").GetValue(window)!.ToString() == "Amount" && (string?)Field("_orderProduct").GetValue(window) == "item:bulk" &&
                (string?)Field("_orderAmount").GetValue(window) == "1" && Field("_orderPlan").GetValue(window) == null && !((bool)Field("_producing").GetValue(window)!),
                "Middle order enters the real amount page from ordinary mode; no plan, stock mutation or craft is started.");
            catalog.RegisterRecipe(new Formula("bulk", "test", [], [new RecipeOutput("bulk", 7)]));
            Check(!(bool)Call("BeginOrderDraft", "item:bulk")! && File.ReadAllText(file) == saved,
                "An obsolete pattern takes the choice path; the old pattern cannot be silently overwritten.");

            Field("_open").SetValue(window, false);
            Field("_inspector").SetValue(window, new Rect(100, 100, 200, 200));
            Field("_orderPage").SetValue(window, Enum.Parse(Field("_orderPage").FieldType, "Plan"));
            Rect covered = new(108, 110, 28, 30), material = new(145, 116, 40, 22);
            var ordinary = (IList)Field("_itemTargets").GetValue(window)!;
            ordinary.Add((covered, "item:hidden", (RecipeIngredient?)null));
            Field("_firstOrderTarget").SetValue(window, ordinary.Count);
            Call("RegisterPlanItemTarget", material, null, null, false, "item:bulk");
            Check(Call("MiddleOrderItemAt", covered.center) == null && (string?)Call("MiddleOrderItemAt", material.center) == "item:bulk" &&
                Call("ItemAt", material.center) == null, "Plan blank space masks underlying slots; the plan item adds a middle target only, not an A/R/U binding.");
            Field("_producing").SetValue(window, true);
            Check(Call("MiddleOrderItemAt", material.center) == null, "A running crafting job retains its surface.");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
