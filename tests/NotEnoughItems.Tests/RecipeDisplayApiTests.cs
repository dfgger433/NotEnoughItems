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
