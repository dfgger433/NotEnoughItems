using System.Collections;
using System.Reflection;
using NotEnoughItems;
using ProviderRecipe = NotEnoughItems.Recipe;

internal static class PlanPreviewTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static Type TypeOf(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static object New(string type, params object?[] args) => Activator.CreateInstance(TypeOf(type), Instance, null, args, null)!;
    private static T Prop<T>(object obj, string name) => (T)obj.GetType().GetProperty(name, Instance)!.GetValue(obj)!;
    private static object[] Rows(object obj, string name) => Prop<IEnumerable>(obj, name).Cast<object>().ToArray();
    private static string Id(object row) => Prop<string>(Prop<object>(row, "Amount"), "ItemId");
    private static double Count(object row, string field) => (double)row.GetType().GetField(field, Instance)!.GetValue(row)!;
    private static Array Of(string type, params object[] values)
    {
        var array = Array.CreateInstance(TypeOf(type), values.Length);
        for (int i = 0; i < values.Length; i++) array.SetValue(values[i], i);
        return array;
    }

    internal static void Run()
    {
        var gear = new ProviderRecipe("preview-gear", "work", [new RecipeIngredient("ingot", 2)], [new RecipeOutput("gear")]);
        var smelt = new ProviderRecipe("preview-smelt", "work", [new RecipeIngredient("ore", 2)], [new RecipeOutput("ingot", 3)]);
        var entries = Of("BookmarkChainBalanceEntry", New("BookmarkChainBalanceEntry", "item:gear", 1, gear, false, null),
            New("BookmarkChainBalanceEntry", "item:ingot", 1, smelt, false, null));
        var calculate = TypeOf("BookmarkChainBalance").GetMethod("Calculate")!;
        object WithStock(int ingots) => New("PlanPreviewModel", calculate.Invoke(null,
            [new Catalog(), entries, new Dictionary<string, int> { ["item:ingot"] = ingots }, null]), null);

        var full = WithStock(2);
        Check(Rows(full, "Materials").Select(Id).ToHashSet().SetEquals(["item:gear", "item:ingot"]), "Covered ingots remove the ore row.");
        var ingot = Rows(full, "Materials").Single(row => Id(row) == "item:ingot");
        Check(Count(ingot, "Stored") == 2 && Count(ingot, "Craft") == 0 && Count(ingot, "Missing") == 0, "Only allocated stock supplies the covered input.");
        Check(!Rows(full, "Nodes").Any(node => Prop<int>(node, "Step") == 1), "No smelting graph node when ingots cover the request.");

        var partial = WithStock(1);
        var materials = Rows(partial, "Materials");
        ingot = materials.Single(row => Id(row) == "item:ingot");
        Check(Count(ingot, "Stored") == 1 && Count(ingot, "Craft") == 3, "One carried ingot and one three-ingot batch share a single cell.");
        Check(Id(materials[0]) == "item:ore" && Count(materials[0], "Missing") == 2, "Missing ore is shown first.");
        var nodes = Rows(partial, "Nodes");
        var linked = nodes.Single(n => Prop<int>(n, "Step") == 1);
        int producing = Prop<int>(linked, "Parent");
        Check(Prop<int>(nodes[producing], "Step") == 0 && Prop<double>(linked, "Quantity") == 1,
            "The edge to the intermediate carries the single allocated unit, independent of the three-unit batch.");
        Check(nodes.Any(n => Prop<int>(n, "Parent") == producing && Id(n) == "item:ingot" && Prop<int>(n, "Step") == -1 && Prop<double>(n, "Quantity") == 1),
            "The same consumer also shows its physical ingot allocation.");

        var missing = New("BookmarkChainBalanceAmount", "item:no-pattern", 5d, 5d, 0d, false, false, null, -1, 0d);
        var amounts = Of("BookmarkChainBalanceAmount", missing);
        var emptyPlan = New("BookmarkChainBalanceResult", amounts, amounts, Of("BookmarkChainBalanceAmount"), amounts,
            Of("BookmarkChainBalanceStep"), Of("BookmarkChainDiagnostic"), null, null);
        var preview = New("PlanPreviewModel", emptyPlan, null);
        var missingNode = Rows(preview, "Nodes").Single();
        Check(Count(Rows(preview, "Materials").Single(), "Missing") == 5 &&
            Prop<object>(missingNode, "Alert").ToString() == "Missing",
            "A missing target remains visible in both views when no recipe steps exist.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
