using System.Reflection;
using System.Runtime.CompilerServices;
using NotEnoughItems;
using UnityEngine;
using Category = NotEnoughItems.RecipeCategory;
using Row = NotEnoughItems.Recipe;

internal static class RecipeDisplayApiTests
{
    private const string Owner = "nei.tests.display", Other = "nei.tests.other";
    private const string Product = "item:test.plate";
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Type Window = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;

    // Use the shipped window and its actual caches, without drawing Unity GUI in the test process.
    private sealed class Inspector : IDisposable
    {
        private readonly BookmarkStorageTests.TestDirectory _storage = new();
        private readonly object _window;

        internal Inspector()
        {
            var config = _storage.OpenConfig(false);
            var plugin = RuntimeHelpers.GetUninitializedObject(Window.GetField("_plugin", Instance)!.FieldType);
            plugin.GetType().GetField("_language", Instance)!.SetValue(plugin, config.Bind("test", "language", "en"));
            _window = Activator.CreateInstance(Window, Instance, null, [plugin, config, _storage.Patterns], null)!;
        }

        internal object? Call(string name, params object?[] args) => Window.GetMethod(name, Instance)!.Invoke(_window, args);
        internal void Set(string name, object? value) => Window.GetField(name, Instance)!.SetValue(_window, value);
        internal object[] Methods(string id = Product, bool usage = false)
        {
            Call("LookupShortcut", id, usage, null);
            return (object[])Call("GetRecipeMethods")!;
        }

        public void Dispose() => _storage.Dispose();
    }

    private static object Field(object method, string name) => method.GetType().GetProperty(name, Instance)!.GetValue(method)!;
    private static IReadOnlyList<Row> Rows(object method) => (IReadOnlyList<Row>)Field(method, "Recipes");

    internal static void Lookup()
    {
        using var window = new Inspector();
        var normal = new Row("plate", "press", [], [new RecipeOutput(Product)], source: Owner);
        var icon = (Sprite)RuntimeHelpers.GetUninitializedObject(typeof(Sprite));
        var method = new Category("press", "Cold press", "machine", "Keep cold", icon);
        var plate = new Row("plate", "press", [new RecipeIngredient("", requiredTag: "metal"), new RecipeIngredient("die", isCatalyst: true)],
            [new RecipeOutput(Product, 2), new RecipeOutput("test.oil", 40, isLiquid: true)], name: "Stamp", description: "Two at once");
        var second = new Row("alt", "PRESS", [new RecipeIngredient("blank", 3)], [new RecipeOutput("test.plate")]);
        var liquid = new Row("fluid", "press", [], [new RecipeOutput("test.plate", 10, isLiquid: true)]);
        var neighbor = new Row("plate", "press", [new RecipeIngredient("", qualityId: "cut")], [new RecipeOutput(Product)]);
        try
        {
            RecipeApi.ReplaceSource(Owner, [new Category("press", "Original")], [normal]);
            var original = window.Methods().Single();
            int revision = Catalog.Shared.Revision;
            Check(RecipeDisplayApi.ApiVersion == 1 && Rows(original).Single() == normal, "Start with the ordinary producer.");
            var supplied = new List<Row> { plate, liquid, second };
            RecipeDisplayApi.RegisterMethod(Owner, method, supplied, "virtual:stamp", "CP");
            supplied.Clear();
            RecipeDisplayApi.RegisterMethod(Other, new Category("press", "Other"), [neighbor]);
            var tabs = window.Methods();
            Check(tabs.Length == 3 && ReferenceEquals(tabs, window.Methods()) && Rows(tabs[0]).Single() == normal &&
                Rows(tabs[1]).SequenceEqual([plate, second]) && Rows(tabs[2]).Single() == neighbor &&
                tabs.Select(tab => Field(tab, "Id")).Distinct().Count() == 3, "Snapshot alternatives and append without merging local IDs.");
            Check(Field(tabs[0], "DisplayOnly") is false && Field(tabs[1], "DisplayOnly") is true &&
                Equals(Field(tabs[1], "Name"), "Cold press") && Equals(Field(tabs[1], "Description"), "Keep cold") &&
                ReferenceEquals(Field(tabs[1], "Icon"), icon) && Equals(Field(tabs[1], "TabIconItemId"), "virtual:stamp") &&
                Equals(Field(tabs[1], "TabLabel"), "CP") && Equals(Field(tabs[1], "MachineId"), "machine"),
                "Keep the method icon, independent fallback, description and machine on the real tab.");
            Check(Catalog.Shared.Revision == revision && Catalog.Shared.GetRecipesProducing(Product).SequenceEqual([normal]) &&
                Catalog.Shared.GetRecipesUsing("die").Count == 0 && !Catalog.Shared.Recipes.Contains(plate) &&
                window.Call("CanChooseOrderRecipe", "liquid:test.oil") is false, "No catalog rebuild or new producers for orders.");
            window.Call("EnsureDiagramRevision");
            Check(!Equals(window.Call("RequirementToken", plate, 0), window.Call("RequirementToken", neighbor, 0)),
                "Same row ID and default source must not share expanded candidates across tabs.");
            window.Set("_awaitingOrderPattern", Product);
            Check(Rows(window.Methods().Single()).Single() == normal, "Pattern selection excludes displays.");
            window.Set("_awaitingOrderPattern", null);
            Check(window.Methods(Product, true).Length == 0 && window.Methods("item:die", true).Length == 0 &&
                window.Methods("item:test.oil").Length == 0 && Rows(window.Methods("LIQUID:test.OIL").Single()).Single() == plate &&
                Rows(window.Methods("liquid:test.plate").Single()).Single() == liquid, "Only matching production queries, including byproducts.");

            RecipeApi.Refresh();
            Check(window.Methods().Length == 3, "Native refresh retains displays.");
            RecipeDisplayApi.RegisterMethod(Owner.ToUpperInvariant(), new Category("PRESS", "Revised"), [second]);
            var replaced = window.Methods();
            Check(replaced.Length == 3 && Rows(replaced[1]).Single() == second && Equals(Field(replaced[1], "Name"), "Revised") &&
                string.Equals((string)Field(replaced[1], "Id"), (string)Field(tabs[1], "Id"), StringComparison.OrdinalIgnoreCase) &&
                window.Methods("liquid:test.oil").Length == 0, "Replacement keeps tab selection and drops stale rows and outputs.");
            RecipeDisplayApi.RegisterMethod(Owner, new Category("bench"), [new Row("plate", "bench", [], [new RecipeOutput(Product)])]);
            Check(window.Methods().Length == 4 && RecipeDisplayApi.RemoveMethod(Owner, " Press ") &&
                !RecipeDisplayApi.RemoveMethod(Owner, "press") && window.Methods().Length == 3, "Remove one method, not the whole owner.");
            RecipeDisplayApi.ClearSource(Owner);
            Check(window.Methods().SelectMany(Rows).SequenceEqual([normal, neighbor]), "Cleanup is local to the display provider.");
            RecipeDisplayApi.ClearSource(Other);
            Check(Rows(window.Methods().Single()).Single() == normal, "The open inspector loses the last custom method immediately.");
        }
        finally
        {
            RecipeDisplayApi.ClearSource(Owner);
            RecipeDisplayApi.ClearSource(Other);
            RecipeApi.ClearSource(Owner);
        }
    }

    internal static void NativeOverlay()
    {
        var original = Recipes.recipes;
        var native = new global::Recipe { index = 0, items = [new RecipeItem(.6f)
            { specific = true, specificId = "test.file", destroyItem = false }],
            result = new RecipeResult { id = "test.plate", amount = 1, resultCondition = 1 } };
        var other = new global::Recipe { index = 1, items = [], result = native.result };
        try
        {
            Recipes.recipes = [native, other];
            RecipeApi.Refresh();
            var catalog = RecipeApi.Catalog;
            Row Current() => catalog.GetRecipesProducing(Product).Single(r => r.NativeRecipe == native);
            var before = Current();
            var pattern = new RecipePattern(Product, before.Source, before.Id, RecipePattern.Fingerprint(before));
            var slots = new Dictionary<int, RecipeSlotOverlay> { [0] = new(-20, conditionCost: .2f, tooltipExtra: "file wear") };
            RecipeApi.SetRecipeOverlay(Owner, native, new(20, .9f, badge: "+20%", tooltipExtra: "polished"), slots);
            slots.Clear();
            var row = Current();
            Check(row.IsNative && row.NativeIndex == 0 && row.Id == before.Id && row.Source == before.Source &&
                row.CategoryId == before.CategoryId && pattern.Resolve(catalog) == row && catalog.GetRecipesUsing("test.file").Single() == row,
                "Existing encoded patterns, producer and usage indexes must resolve the same native row.");
            Check(row.Outputs.Single() is { Condition: 1, ConditionDeltaPercent: 20, BaseCondition: .9f, Badge: "+20%", TooltipExtra: "polished" } &&
                row.Inputs.Single() is { MinimumCondition: .6f, ConditionDeltaPercent: -20, ConditionCost: .2f, UsesCondition: true } &&
                before.Outputs.Single().Badge == null && catalog.GetRecipesProducing(Product).Count == 2 &&
                catalog.Recipes.Single(r => r.NativeRecipe == other).Outputs[0].Badge == null,
                "Preserve the pre-clamp change without touching the previous snapshot or another producer.");
            using var window = new Inspector();
            Check(Rows(window.Methods().Single()).Count == 2, "Decorations must not introduce a method tab.");
            Recipes.recipes.Reverse();
            RecipeApi.SetRecipeOverlay(Other, native, new(badge: "other"));
            Check(Current().NativeIndex == 1 && Current().Outputs.Single() is { Badge: "other", BaseCondition: .9f },
                "Follow the reference and merge only supplied fields.");
            RecipeApi.ClearSource(Other.ToUpperInvariant());
            Check(Current().Outputs.Single().Badge == "+20%", "Clearing the top layer restores the earlier source.");
            RecipeApi.SetRecipeOverlay(Owner, native, inputs: new Dictionary<int, RecipeSlotOverlay> { [0] = new(0) });
            Check(!Current().Inputs.Single().UsesCondition && Current().Outputs.Single().Badge == null, "Replace the entire owner layer.");
            RecipeApi.ReplaceSource(Owner, [], []);
            Check(Current().Inputs.Single() is { UsesCondition: true, ConditionDeltaPercent: null } && pattern.Resolve(catalog) == Current(),
                "Restore original native billing on source replacement.");
        }
        finally
        {
            Recipes.recipes = original;
            RecipeApi.ClearSource(Owner);
            RecipeApi.ClearSource(Other);
        }
    }

    internal static void SlotTooltips()
    {
        using var window = new Inspector();
        var stock = new RecipeIngredient("stock", 2, minimumCondition: .375f).WithOverlay(new(conditionCost: .1f));
        var tool = new RecipeIngredient("file", isCatalyst: true, minimumCondition: .6f)
            .WithOverlay(new(-20, badge: "T", tooltipExtra: "file wear"));
        var property = new RecipeIngredient("", 2, qualityId: "cut", minimumCondition: .2f);
        var result = new RecipeOutput("plate", 3).WithOverlay(new(20, .9f, badge: "+20%", tooltipExtra: "polished"));
        var row = new Row("stamp", "press", [stock, stock, tool, property],
            [new RecipeOutput("oil", 15, isLiquid: true), result, new RecipeOutput("offcut", condition: .625f)]);
        var decoration = Window.Assembly.GetType("NotEnoughItems.SlotDecoration", true)!;
        string? Badge(object slot)
        {
            var value = decoration.GetMethod("For", BindingFlags.Static | BindingFlags.NonPublic, [slot.GetType()])!.Invoke(null, [slot]);
            return (string?)decoration.GetProperty("Badge", Instance)!.GetValue(value);
        }
        Check(Badge(stock) == null && Badge(result) == null && Badge(tool) == "T" &&
            Badge(tool.WithOverlay(new(badge: "≥60%"))) == null && Badge(result.WithOverlay(new(badge: "Rare"))) == "Rare",
            "Only durability moves off icons; preserve unrelated provider badges on either side.");
        var inputs = ((int Index, double Amount)[])window.Call("DisplayInputs", row)!;
        Check(inputs.SequenceEqual([(0, 4d), (2, 1d), (3, 2d)]), "The tool retains its original index after merging stock.");
        var repair = new global::Recipe { index = 1, isRepair = true,
            items = [new RecipeItem(.25f) { specific = true, specificId = "file", destroyItem = true }],
            result = new RecipeResult { id = "file", amount = 1, resultCondition = .8f } };
        var repairRow = (Row)typeof(Row).GetMethod("FromNative", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [repair, 1, new Dictionary<string, CatalogItem>()])!;
        var repairTip = ((string Title, string Details))window.Call("RecipeSlotTooltip", repairRow, 0, false,
            "item:file", "File", "Repair", null, false)!;
        Check(repairTip.Title == "File" && repairTip.Details.Contains("25%") && repairTip.Details.Contains("<80%"),
            "A repair input shows its own minimum and the exclusive upper bound from its result.");
        (string Title, string Details) Hover(int index, bool output, string id, double? amount, bool preview = false) =>
            ((string, string))window.Call("RecipeSlotTooltip", row, index, output, id, "Slot", "Base", amount, preview)!;
        var seen = new List<PlanTooltipContext>();
        try
        {
            RecipeApi.RegisterPlanTooltip(Owner, context =>
            {
                seen.Add(context);
                return new PlanTooltipOverlay(title: "Custom", details: context.Role == "tool" ? "" : "Replace");
            });
            Check(Hover(inputs[0].Index, false, stock.BrowseId, inputs[0].Amount) == ("Custom", "Replace") &&
                seen.Single() is { Role: "input", SlotIndex: 0, ItemId: "item:stock", Quantity: 4, IsLiquid: false } &&
                seen[0].Details.Contains("37.5%") && seen[0].Details.Contains("-10%"), "Supply both the threshold and wear before replacement.");
            Check(Hover(inputs[1].Index, false, tool.BrowseId, null) == ("Custom", "") &&
                seen[1] is { Role: "tool", SlotIndex: 2, Quantity: 1 } && seen[1].Details.Contains("60%") &&
                seen[1].Details.Contains("-20%\nfile wear"), "A retained tool allows removing all recipe notes.");
            Hover(1, true, result.BrowseId, 3);
            Check(seen[2] is { Role: "output", SlotIndex: 1, Quantity: 3, ItemId: "item:plate" } &&
                seen[2].Details == "Base\n90% → 100% (+20%)\npolished", "A clamped product keeps its original change exactly once.");
            Hover(0, true, "liquid:oil", 15);
            Hover(2, true, "item:offcut", null);
            Check(seen[3] is { IsLiquid: true, Quantity: 15, Details: "Base" } && seen[4].Details.Contains("62.5%"),
                "Only solids report condition; preserve fractional condition without an overlay.");
            Hover(3, false, "item:knife", null, preview: true);
            Hover(3, false, "item:knife", null);
            Check(seen[5].ItemId == property.BrowseId && seen[5].Title.Contains("cut") && seen[6].ItemId == "item:knife" &&
                seen.Skip(5).All(context => context.SlotIndex == 3 && context.Details.Contains("20%")),
                "Rotating requirements and concrete choices retain the same slot, not the same tooltip subject.");
            Check(seen.Count == 7 && seen.All(context => context is { RecipeId: "stamp", TargetId: null, TargetQuantity: 0,
                Stored: 0, Craft: 0, Missing: 0, Startup: 0 }), "Each recipe hit invokes providers once without order data.");
        }
        finally { RecipeApi.RemovePlanTooltip(Owner); }
    }

    internal static void AtomicReplacement()
    {
        using var window = new Inspector();
        var method = new Category("press");
        var row = new Row("one", "press", [], [new RecipeOutput(Product)]);
        IEnumerable<Row> Broken()
        {
            yield return row;
            throw new InvalidOperationException("provider failed");
        }
        try
        {
            RecipeDisplayApi.RegisterMethod(Owner, method, [row]);
            var initial = window.Methods();
            void Reject(IEnumerable<Row> rows, string source = Owner)
            {
                try { RecipeDisplayApi.RegisterMethod(source, method, rows); }
                catch (ArgumentException) { return; }
                throw new InvalidOperationException("Invalid registration accepted.");
            }
            Reject([row], " ");
            Reject(null!);
            Reject([]);
            Reject([null!]);
            Reject([row, new Row("ONE", "press", [], row.Outputs)]);
            Reject([new Row("two", "another", [], row.Outputs)]);
            Reject([new Row("two", "press", [], [])]);
            Reject([new Row("two", "press", [], [new RecipeOutput(Product, 0)])]);
            Reject([new Row("two", "press", [new RecipeIngredient("ore", float.NaN)], row.Outputs)]);
            try { RecipeDisplayApi.RegisterMethod(Owner, method, Broken()); }
            catch (InvalidOperationException e) when (e.Message == "provider failed") { }
            Check(!RecipeDisplayApi.RemoveMethod(Owner, null!) && ReferenceEquals(initial, window.Methods()) &&
                Rows(initial.Single()).Single() == row, "Failed replacements never publish partial rows or invalidate the tab.");
        }
        finally { RecipeDisplayApi.ClearSource(Owner); }
        Check(window.Methods().Length == 0, "Removing the only result restores the empty lookup.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
