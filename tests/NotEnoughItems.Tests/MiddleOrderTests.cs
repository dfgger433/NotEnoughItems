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
        var window = Activator.CreateInstance(type, flags, null, [plugin, config, root], null)!;
        object? Call(string name, params object?[] args) => type.GetMethod(name, flags)!.Invoke(window, args);
        FieldInfo Field(string name) => type.GetField(name, flags)!;
        var setSink = assembly.GetType("NotEnoughItems.NeiDiagnostics", true)!
            .GetMethod("SetSink", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Action<Action<string>?>>();
        var logs = new List<string>();
        bool Logged(string text) => logs.Any(line => line.Contains(text, StringComparison.Ordinal));
        const string provider = "fixture\"\\author";
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("shared"));
        catalog.RegisterItem(new CatalogItem("shared", kind: CatalogItemKind.Liquid));
        var bulk = new Formula("bulk", "test", [], [new RecipeOutput("bulk", 2)], source: provider);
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
            setSink(logs.Add);
            Check(Call("BeginOrderDraft", "item:bulk", "catalog")!.ToString() == "ChoosePattern" &&
                Logged("[order.draft] phase=open source=catalog product=\"item:bulk\" result=choose_pattern pattern=missing") &&
                (string?)Field("_awaitingOrderPattern").GetValue(window) == "item:bulk" &&
                (string?)Field("_item").GetValue(window) == "item:bulk" && (bool)Field("_open").GetValue(window)! &&
                !(bool)Field("_usage").GetValue(window)! && Field("_orderProduct").GetValue(window) == null &&
                (!Directory.Exists(root) || Directory.GetFiles(root, "*.json").Length == 0),
                "An unencoded item opens production lookup without even writing a single-producer pattern.");
            Check((bool)libraryType.GetMethod("TrySave", flags)!.Invoke(library, [bulk, "item:bulk", null])!, "Create one explicitly encoded fixture.");
            var file = Directory.GetFiles(root, "*.json").Single();
            string saved = File.ReadAllText(file);
            Call("OpenMiddleOrder", "item:bulk"); // A sidebar request can enter order mode directly.
            Check((bool)Field("_orderMode").GetValue(window)! && !(bool)Field("_open").GetValue(window)! &&
                Field("_orderPage").GetValue(window)!.ToString() == "Amount" && (string?)Field("_orderProduct").GetValue(window) == "item:bulk" &&
                (string?)Field("_orderAmount").GetValue(window) == "1" && Field("_orderPlan").GetValue(window) == null && !((bool)Field("_producing").GetValue(window)!),
                "Middle order enters the real amount page from ordinary mode; no plan, stock mutation or craft is started.");
            Call("OpenMiddleOrder", "item:bulk"); // Replace this draft without a mode exit/entry or another load.
            Check(logs.Count(line => line.Contains("[order.mode]")) == 1 && Logged("[order.mode] phase=enter source=middle") &&
                logs.Count(line => line.Contains("[order.pattern] phase=load")) == 1 && Logged("result=ok patterns=1 issues=0") &&
                logs.Count(line => line.Contains("[order.draft] phase=open source=middle") && line.Contains("result=amount pattern=resolved quantity=1") &&
                    line.Contains("provider=\"fixture\\\"\\\\author\"")) == 2,
                "Middle requests log real drafts, quoted provider IDs and only one actual mode transition/load.");
            Call("BackOrderTerminal");
            Check(Logged("[order.draft] phase=back from=amount to=library product=\"item:bulk\""), "Back logs the discarded product.");
            string unavailable = "virtual:no\nproducer";
            Check(Call("BeginOrderDraft", unavailable, "catalog")!.ToString() == "NoProducer" &&
                Logged("product=\"virtual:no\\u000Aproducer\" result=no_producer pattern=missing"), "Untrusted ID is escaped on a no-producer draft.");
            catalog.RegisterRecipe(new Formula("bulk", "test", [], [new RecipeOutput("bulk", 7)], source: provider));
            Check(Call("BeginOrderDraft", "item:bulk", "catalog")!.ToString() == "ChoosePattern" &&
                Logged("result=choose_pattern pattern=unresolved") && File.ReadAllText(file) == saved,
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
            Field("_producing").SetValue(window, false);
            Field("_treeOpen").SetValue(window, true);
            Check(Call("MiddleOrderItemAt", material.center) == null,
                "The bookmark dependency tree reserves middle drag for panning.");
            Field("_treeOpen").SetValue(window, false);

            Field("_screenWidthPx").SetValue(window, 1280);
            Field("_screenHeightPx").SetValue(window, 720);
            Field("_width").SetValue(window, 1280f);
            Field("_height").SetValue(window, 720f);
            Field("_center").SetValue(window, new Rect(343, 68, 594, 601));
            Call("PositionPanels");
            Call("RefreshOrderLibraryLayout");
            ordinary.Clear();
            ((IList)Field("_planOrderTargets").GetValue(window)!).Clear();
            Call("ToggleBookmark", "item:shared", 1);
            var left = (Rect)Field("_left").GetValue(window)!;
            var bookmarkSlot = new Rect(left.x + 15, left.y + 35, 20, 20);
            var layout = Field("_catalogLayout").GetValue(window)!;
            var grid = (Rect)layout.GetType().GetField("Grid", flags)!.GetValue(layout)!;
            var catalogSlot = new Rect(grid.x + 2, grid.y + 2, 20, 20);
            ordinary.Add((bookmarkSlot, "item:shared", (RecipeIngredient?)null));
            ordinary.Add((catalogSlot, "liquid:shared", (RecipeIngredient?)null));
            Field("_firstOrderTarget").SetValue(window, ordinary.Count);
            Field("_orderMode").SetValue(window, false);
            Check((string?)Call("MiddleOrderItemAt", bookmarkSlot.center) == "item:shared" &&
                (string?)Call("MiddleOrderItemAt", catalogSlot.center) == "liquid:shared",
                "Both NEI sidebars accept middle orders beside the native backpack.");

            var recipePanel = Field("_recipePanel").GetValue(window)!;
            var recipeBounds = (Rect)recipePanel.GetType().GetField("Bounds", flags)!.GetValue(recipePanel)!;
            var recipeSlot = new Rect(recipeBounds.center - Vector2.one * 10, Vector2.one * 20);
            ordinary.Add((recipeSlot, "item:bulk", (RecipeIngredient?)null));
            Field("_open").SetValue(window, true);
            Check((string?)Call("ItemAt", recipeSlot.center) == "item:bulk" &&
                Call("MiddleOrderItemAt", recipeSlot.center) == null &&
                (string?)Call("MiddleOrderItemAt", catalogSlot.center) == "liquid:shared",
                "The central recipe popup keeps normal item lookup and leaves exposed sidebar middle orders available.");
            Field("_orderMode").SetValue(window, true);
            Check(Call("MiddleOrderItemAt", recipeSlot.center) == null,
                "An open recipe is outside the order terminal even in order mode.");
            Field("_open").SetValue(window, false);
            ordinary.RemoveAt(ordinary.Count - 1);
            Field("_orderPage").SetValue(window, Enum.Parse(Field("_orderPage").FieldType, "Library"));
            var libraryLayout = new OrderTerminalLayout(1280, 720, 1f);
            var librarySlot = libraryLayout.Cell(0);
            ordinary.Add((librarySlot, "item:bulk", (RecipeIngredient?)null));
            Check((string?)Call("MiddleOrderItemAt", librarySlot.center) == "item:bulk" &&
                Call("MiddleOrderItemAt", libraryLayout.Cell(1).center) == null,
                "A visible pattern slot accepts middle orders while an empty pattern slot does not.");
            var view = Field("_orderPatternView");
            view.SetValue(window, Enum.Parse(view.FieldType, "Management"));
            Check(Call("MiddleOrderItemAt", librarySlot.center) == null &&
                Call("BackOrderTerminal") is true && view.GetValue(window)!.ToString() == "Terminal",
                "Management rejects even a stale middle-order hit, and Back returns to the orderable rack.");

            Field("_patternSearch").SetValue(window, "private search draft");
            File.WriteAllText(file, "not valid JSON");
            Call("ReloadOrderPatterns", "reload_button");
            Call("ResetView");
            Call("ResetView");
            Check(Logged("[order.pattern] phase=load source=reload_button result=issues patterns=0 issues=1") &&
                !Logged(Path.GetFileName(file)) && !Logged(root) && !Logged("private search draft"), "A bad reload reports counts, not file details or the filter.");
            Check(logs.Count(line => line.Contains("[order.mode] phase=exit source=view_reset")) == 1,
                "Resetting an active order reports its exit once; resetting an idle view does not.");
            setSink(null);
            int stopped = logs.Count;
            Call("BeginOrderDraft", "item:bulk", "catalog");
            Check(logs.Count == stopped, "Real drafts remain silent after disabling diagnostics.");
        }
        finally
        {
            setSink(null);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
