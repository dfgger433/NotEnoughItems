using System.Collections;
using System.Reflection;
using NotEnoughItems;
using UnityEngine;
using ProviderRecipe = NotEnoughItems.Recipe;

internal static class PlanPreviewTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static Type TypeOf(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static object New(string type, params object?[] args) => Activator.CreateInstance(TypeOf(type), Instance, null, args, null)!;
    private static T Prop<T>(object obj, string name) => (T)obj.GetType().GetProperty(name, Instance)!.GetValue(obj)!;
    private static object? Call(object obj, string method, params object[] args) => obj.GetType().GetMethod(method, Instance)!.Invoke(obj, args);
    private static object[] Rows(object obj, string name) => Prop<IEnumerable>(obj, name).Cast<object>().ToArray();
    private static string Id(object row) => Prop<string>(Prop<object>(row, "Amount"), "ItemId");
    private static string Role(object row) => Prop<object>(row, "Role").ToString()!;
    private static int Parent(object node) => Prop<int>(node, "Parent");
    private static double Units(object node) => Prop<double>(node, "Quantity");
    private static string OrderCount(object row) => Prop<string>(Prop<object>(row, "OrderQuantity"), "FullText");
    private static double Count(object row, string field) => (double)row.GetType().GetField(field, Instance)!.GetValue(row)!;
    private static Array Of(string type, params object[] values)
    {
        var array = Array.CreateInstance(TypeOf(type), values.Length);
        for (int i = 0; i < values.Length; i++) array.SetValue(values[i], i);
        return array;
    }

    internal static void Run()
    {
        var gear = new ProviderRecipe("preview-gear", "work", [new RecipeIngredient("ingot", 2).WithOverlay(new(badge: "A", tooltipExtra: "grade A"))],
            [new RecipeOutput("gear").WithOverlay(new(20, .9f, tooltipExtra: "polished"))]);
        var smelt = new ProviderRecipe("preview-smelt", "work", [new RecipeIngredient("ore", 2)], [new RecipeOutput("ingot", 3)]);
        var entries = Of("BookmarkChainBalanceEntry", New("BookmarkChainBalanceEntry", "item:gear", 1, gear, false, null),
            New("BookmarkChainBalanceEntry", "item:ingot", 1, smelt, false, null));
        var calculate = TypeOf("BookmarkChainBalance").GetMethod("Calculate")!;
        object WithStock(int ingots) => New("PlanPreviewModel", calculate.Invoke(null,
            [new Catalog(), entries, new Dictionary<string, int> { ["item:ingot"] = ingots }, null]), null);

        var full = WithStock(2);
        foreach (var rows in new[] { Rows(full, "Materials"), Rows(full, "Nodes").Where(n => Role(n) == "Request").ToArray() })
        {
            var result = Prop<object>(rows.Single(r => Id(r) == "item:gear"), "Decoration");
            var input = Prop<object>(rows.Single(r => Id(r) == "item:ingot"), "Decoration");
            Check(Prop<string?>(result, "Badge") == null && Prop<string>(result, "Details") == "90% → 100% (+20%)\npolished" &&
                Prop<string>(input, "Badge") == "A" && Prop<string>(input, "Details").Contains("grade A"),
                "List and tree must retain the selected output's configured change and the consuming slot's note.");
        }
        Check(Rows(full, "Materials").Select(Id).ToHashSet().SetEquals(["item:gear", "item:ingot"]), "Covered ingots remove the ore row.");
        var ingot = Rows(full, "Materials").Single(row => Id(row) == "item:ingot");
        Check(Count(ingot, "Stored") == 2 && Count(ingot, "Craft") == 0 && Count(ingot, "Missing") == 0, "Only allocated stock supplies the covered input.");
        Check(Prop<string>(ingot, "RecipeId") == gear.Id, "The only consumer supplies recipe context for stored inputs.");
        Check(!Rows(full, "Nodes").Any(node => Prop<int>(node, "Step") == 1), "No smelting graph node when ingots cover the request.");

        var canvas = New("PlanTreeCanvas");
        var fullNodes = Prop<object>(full, "Nodes");
        Call(canvas, "Layout", fullNodes);
        for (int cycle = 0; cycle < 2; cycle++)
        {
            Call(canvas, "ToggleAvailable", fullNodes);
            Check(Prop<bool>(canvas, "HidingAvailable") && Prop<bool[]>(canvas, "Visible").Contains(false),
                "Hide available collapses supplied branches and offers Show all.");
            Call(canvas, "ToggleAvailable", fullNodes);
            Check(!Prop<bool>(canvas, "HidingAvailable") && Prop<bool[]>(canvas, "Visible").All(v => v),
                "Show all makes every node visible again on each toggle cycle.");
        }
        Call(canvas, "ToggleAvailable", fullNodes);
        Call(canvas, "Reset");
        Check(!Prop<bool>(canvas, "HidingAvailable"), "A new plan starts in the full-tree mode.");

        var partial = WithStock(1);
        var materials = Rows(partial, "Materials");
        ingot = materials.Single(row => Id(row) == "item:ingot");
        Check(Count(ingot, "Stored") == 1 && Count(ingot, "Craft") == 3, "One carried ingot and one three-ingot batch share a single cell.");
        Check(Prop<string>(ingot, "RecipeId") == smelt.Id && (long)ingot.GetType().GetField("Batches", Instance)!.GetValue(ingot)! == 1,
            "The report identifies the producing recipe and counts batches, not units.");
        Check(OrderCount(ingot) == "4", "An unblocked order slot shows its combined stock and production.");
        Check(Id(materials[0]) == "item:ore" && Count(materials[0], "Missing") == 2, "Missing ore is shown first.");
        var nodes = Rows(partial, "Nodes");
        var linked = nodes.Single(n => Prop<int>(n, "Step") == 1);
        int request = Parent(linked);
        Check(Role(nodes[request]) == "Request" && Units(nodes[request]) == 2 && Prop<int>(nodes[Parent(nodes[request])], "Step") == 0,
            "The consuming step has one ingot request for both sources.");
        Check(Role(linked) == "Craft" && Units(linked) == 1 && nodes.Any(n => Parent(n) == request && Role(n) == "Stored" && Units(n) == 1),
            "A single allocated ingot comes from the three-ingot batch and one comes from stock.");
        Check(nodes.Count(n => Id(n) == "item:gear" && Role(n) == "Request") == 1 && Role(nodes.Single(n => Parent(n) == 0)) == "Craft",
            "Only the request paints the product item, its child represents the manufacturing operation.");

        var missing = Amount("item:no-pattern", 5);
        var amounts = Of("BookmarkChainBalanceAmount", missing);
        var emptyPlan = New("BookmarkChainBalanceResult", amounts, amounts, Of("BookmarkChainBalanceAmount"), amounts,
            Of("BookmarkChainBalanceStep"), Of("BookmarkChainDiagnostic"), null, null);
        var preview = New("PlanPreviewModel", emptyPlan, null);
        var missingNodes = Rows(preview, "Nodes");
        Check(Count(Rows(preview, "Materials").Single(), "Missing") == 5 && missingNodes.Length == 2 &&
            Prop<object>(missingNodes[0], "Alert").ToString() == "Missing" && Role(missingNodes[1]) == "Missing" && Units(missingNodes[1]) == 5,
            "A missing target with no recipe still has an explicit missing operation.");

        var water = New("BookmarkChainBalanceAmount", "liquid:water", 500d, 500d, 300d, true, false, null, -1, 0d);
        var liquid = New("PlanPreviewModel+Material", water);
        void Set(string field, double count) => liquid.GetType().GetField(field, Instance)!.SetValue(liquid, count);
        Set("Stored", 300);
        Set("Startup", 50);
        Check(OrderCount(liquid) == "50mL", "A startup warning shows the starting supply, with liquid units.");
        Set("Missing", 150);
        Check(OrderCount(liquid) == "150mL", "An external shortage takes precedence over startup and stock in a single slot.");

        var producedPart = Amount("item:part", 1);
        var partRaw = Amount("item:raw", 2);
        var makePart = new ProviderRecipe("preview-part", "work", [new RecipeIngredient("raw")], [new RecipeOutput("part")]);
        var usePart = new ProviderRecipe("preview-use", "work", [new RecipeIngredient("part")], [new RecipeOutput("final")]);
        var partStep = New("BookmarkChainBalanceStep", 1, makePart, 1,
            Of("BookmarkChainBalanceAmount", partRaw), Of("BookmarkChainBalanceAmount", producedPart), false);
        var useStep = New("BookmarkChainBalanceStep", 0, usePart, 1,
            Of("BookmarkChainBalanceAmount", producedPart), Of("BookmarkChainBalanceAmount", Amount("item:final", 1)), true);
        var producedPlan = New("BookmarkChainBalanceResult", Of("BookmarkChainBalanceAmount", Amount("item:final", 1)),
            Of("BookmarkChainBalanceAmount", producedPart, partRaw), Of("BookmarkChainBalanceAmount"),
            Of("BookmarkChainBalanceAmount", producedPart, partRaw),
            Of("BookmarkChainBalanceStep", useStep, partStep), Of("BookmarkChainDiagnostic"), null, null);
        var producedPreview = Rows(New("PlanPreviewModel", producedPlan, null), "Materials");
        Check(Count(producedPreview.Single(row => Id(row) == "item:part"), "Missing") == 0 &&
            Count(producedPreview.Single(row => Id(row) == "item:raw"), "Missing") == 2,
            "A production-short intermediate keeps its craft row but is not billed as a raw material; only the actual base input is missing.");

        CheckRepeatedSlots();
        CheckLayout(partial);
        CheckPreviewRetry(calculate.Invoke(null, [new Catalog(), entries, new Dictionary<string, int>(), null])!);
    }

    private static void CheckPreviewRetry(object plan)
    {
        var config = new BepInEx.Configuration.ConfigFile(Path.Combine(Path.GetTempPath(), "nei-preview-" + Guid.NewGuid() + ".cfg"), false)
            { SaveOnConfigSet = false };
        var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(TypeOf("Plugin"));
        plugin.GetType().GetField("_language", Instance)!.SetValue(plugin, config.Bind("NotEnoughItems", "Language", "en"));
        var window = New("NeiWindow", plugin, config, config.ConfigFilePath + ".data");
        var state = window.GetType().GetField("_orderPreview", Instance)!.GetValue(window)!;
        object? Field(object owner, string key) => owner.GetType().GetField(key, Instance)!.GetValue(owner);
        var catalog = window.GetType().GetField("_catalog", Instance)!;
        catalog.SetValue(window, null); // Interrupt the first card's display-name lookup.
        try { Call(window, "PreparePlanPreview", state, plan, null!); throw new InvalidOperationException("Expected interrupted preparation."); }
        catch (TargetInvocationException ex) when (ex.InnerException is NullReferenceException) { }
        Check(Field(state, "Plan") == null, "An interrupted preview must not cache a blank report.");
        catalog.SetValue(window, new Catalog());
        Call(window, "PreparePlanPreview", state, plan, null!);
        var cards = (object[])Field(state, "Materials")!;
        var nodes = (object[])Field(state, "Nodes")!;
        Check(Field(state, "Plan") == plan && cards.Length == 3 && nodes.Length > 3 &&
            cards.Any(c => Field(c, "Badge") is "A" && ((string)Field(c, "Note")!).Contains("grade A")) &&
            cards.Any(c => Field(c, "Badge") == null && ((string)Field(c, "Note")!).Contains("Missing")) &&
            nodes.All(c => !string.IsNullOrEmpty((string?)Field(c, "Title"))),
            "The same plan builds decorated and plain cards in both views after retry.");
    }

    private static object Amount(string id, double units, double available = 0, double planned = 0, int slot = -1) =>
        New("BookmarkChainBalanceAmount", id, units, units, available, false, false, null, slot, planned);

    private static void CheckRepeatedSlots()
    {
        var craft = new ProviderRecipe("make-sail", "work", Enumerable.Range(0, 5).Select(_ => new RecipeIngredient("canvas")).ToArray(), [new RecipeOutput("sail", 3)]);
        var weave = new ProviderRecipe("weave", "work", Array.Empty<RecipeIngredient>(), [new RecipeOutput("canvas")]);
        var inputs = Enumerable.Range(0, 5).Select(i => Amount("item:canvas", 1, i < 4 ? 1 : 0, i < 3 ? 1 : 0, i)).ToArray();
        var sail = New("BookmarkChainBalanceStep", 0, craft, 1, Of("BookmarkChainBalanceAmount", inputs), Of("BookmarkChainBalanceAmount", Amount("item:sail", 3)), true);
        object Producer(int step, int units) => New("BookmarkChainBalanceStep", step, weave, units, Of("BookmarkChainBalanceAmount"),
            Of("BookmarkChainBalanceAmount", Amount("item:canvas", units)), false);
        object Edge(int? from, int? to, string id, int units) => New("BookmarkChainBalanceLink", from, to, id, (double)units, from == null);
        var plan = New("BookmarkChainBalanceResult", Of("BookmarkChainBalanceAmount", Amount("item:sail", 2, planned: 2)),
            Of("BookmarkChainBalanceAmount"), Of("BookmarkChainBalanceAmount"), Of("BookmarkChainBalanceAmount"),
            Of("BookmarkChainBalanceStep", Producer(1, 2), Producer(2, 1), sail), Of("BookmarkChainDiagnostic"), null,
            Of("BookmarkChainBalanceLink", Edge(0, null, "item:sail", 2), Edge(1, 0, "item:canvas", 1), Edge(1, 0, "ITEM:CANVAS", 1),
                Edge(2, 0, "item:canvas", 1), Edge(null, 0, "item:canvas", 1)));
        var nodes = Rows(New("PlanPreviewModel", plan, null), "Nodes");
        int canvas = Array.IndexOf(nodes, nodes.Single(n => Role(n) == "Request" && Id(n) == "item:canvas"));
        var sources = nodes.Where(n => Parent(n) == canvas).ToArray();
        Check(Units(nodes[canvas]) == 5 && sources.Length == 4, "Five canvas slots become one ×5 request with its four allocated sources.");
        Check(sources.Where(n => Role(n) == "Craft").Select(n => (Prop<int>(n, "Step"), Units(n))).ToHashSet().SetEquals([(1, 2d), (2, 1d)]),
            "Repeated links to one producer sum, while separate invocations of the same recipe remain inspectable.");
        Check(sources.Any(n => Role(n) == "Stored" && Units(n) == 1) && sources.Any(n => Role(n) == "Missing" && Units(n) == 1),
            "Available and missing quantities survive aggregation.");
        Check(Units(nodes[0]) == 2 && Units(nodes.Single(n => Prop<int>(n, "Step") == 0)) == 2,
            "A two-unit reservation keeps its actual allocation when the minimum batch yields three.");
    }

    private static void CheckLayout(object model)
    {
        var canvas = New("PlanTreeCanvas");
        var raw = Prop<object>(model, "Nodes");
        var nodes = Rows(model, "Nodes");
        Call(canvas, "Layout", raw);
        var at = Prop<Vector2[]>(canvas, "Positions");
        int ingot = Array.FindIndex(nodes, n => Role(n) == "Request" && Id(n) == "item:ingot");
        var sources = Enumerable.Range(0, nodes.Length).Where(i => Parent(nodes[i]) == ingot).ToArray();
        Check(at[0] == Vector2.zero && at[Parent(nodes[ingot])] == new Vector2(0, 26) && at[ingot] == new Vector2(0, 54) &&
            at[sources[0]] == new Vector2(0, 80) && at[sources[1]] == new Vector2(24, 80), "First child is left aligned, with 24-column and 26/28-row pitches.");
        Check(Prop<float>(canvas, "Zoom") == 1 && Prop<Vector2>(canvas, "Scroll") == new Vector2(-8, -8) &&
            (Rect)Call(canvas, "NodeRect", 0)! == new Rect(5, 5, 24, 24) &&
            (int)TypeOf("PlanTreeCanvas").GetField("Icon", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()! == 16,
            "At initial zoom the root icon begins at (8,8) inside a 24-pixel frame.");
        Vector2 size = new(203, 170), pointer = new(25, 31);
        var anchor = (Vector2)Call(canvas, "ToCanvas", pointer)!;
        Call(canvas, "Wheel", pointer, size, 1, false, true);
        Check(Math.Abs(Prop<float>(canvas, "Zoom") - 1.4f) < .0001f && (anchor - (Vector2)Call(canvas, "ToCanvas", pointer)!).sqrMagnitude < .0001f,
            "Ctrl-wheel keeps the world point under the cursor fixed.");
        Call(canvas, "Wheel", pointer, size, 40, false, true);
        Check(Prop<float>(canvas, "Zoom") == 8, "Zoom in clamps at 8×.");
        Call(canvas, "Wheel", pointer, size, -80, false, true);
        Check(Prop<float>(canvas, "Zoom") == .1f, "Zoom out clamps at 0.1×.");
        Call(canvas, "Reset");
        var press = new Vector2(16, 16);
        Call(canvas, "Press", press, 0);
        Check((int)Call(canvas, "Release", press + new Vector2(3, 0), size)! == 0, "Motion up to three pixels still clicks the request.");
        Call(canvas, "Press", press, 0);
        Check((int)Call(canvas, "Release", press + new Vector2(4, 0), size)! == -1 && Prop<Vector2>(canvas, "Scroll") == new Vector2(-12, -8),
            "Dragging beyond three pixels pans without collapsing a node.");
        var folded = (HashSet<int>)canvas.GetType().GetField("Folded", Instance)!.GetValue(canvas)!;
        folded.Add(ingot);
        Call(canvas, "Layout", raw);
        Check(sources.All(i => !Prop<bool[]>(canvas, "Visible")[i]) && Prop<Vector2>(canvas, "Extent") == new Vector2(16, 70),
            "Folding removes all source columns, leaving only the visible 16-pixel width.");
        Call(canvas, "GoTo", sources[1], raw);
        Check(!folded.Contains(ingot) && Prop<bool[]>(canvas, "Visible")[sources[1]], "Search opens the exact path to a hidden match.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
