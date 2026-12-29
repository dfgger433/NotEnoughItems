using System.Collections;
using System.Reflection;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class OrderToolTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static Type T(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static object New(string name, params object?[] args) => Activator.CreateInstance(T(name), Members, null, args, null)!;
    private static object[] Rows(object value, string property) => Prop<IEnumerable>(value, property).Cast<object>().ToArray();
    private static TProp Prop<TProp>(object value, string name) => (TProp)value.GetType().GetProperty(name, Members)!.GetValue(value)!;
    private static double Value(object value, string name) => (double)value.GetType().GetField(name, Members)!.GetValue(value)!;
    private static string Id(object value) => Prop<string>(value, "ItemId");
    private static bool Tool(object value) => Prop<bool>(value, "IsCatalyst");
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    internal static void Run()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "nei-order-tools-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try { Verify(dir); }
        finally { Directory.Delete(dir, true); }
    }

    private static void Verify(string dir)
    {
        var catalog = new Catalog();
        object lib = New("RecipePatternLibrary", dir);
        Formula Recipe(string id, RecipeIngredient[] inputs, params RecipeOutput[] outputs)
        {
            var recipe = new Formula(id, "tools", inputs, outputs, source: "test");
            catalog.RegisterRecipe(recipe);
            return recipe;
        }
        object Order(Formula target, int quantity, Dictionary<string, int> stock, params Formula[] dependencies)
        {
            foreach (var r in dependencies.Append(target)) lib.GetType().GetMethod("TrySave", Members)!.Invoke(lib, [r, r.Outputs[0].BrowseId, null]);
            return T("PatternOrderPlanner").GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                .Single(m => m.Name == "Plan" && m.GetParameters().Length == 5).Invoke(null,
                    [catalog, lib, target.Outputs[0].BrowseId, quantity, stock])!;
        }
        object Chain(Formula target, int quantity, Dictionary<string, int> stock, params Formula[] dependencies)
        {
            var entries = Array.CreateInstance(T("BookmarkChainBalanceEntry"), dependencies.Length + 1);
            int index = 0;
            foreach (var r in dependencies.Prepend(target))
                entries.SetValue(New("BookmarkChainBalanceEntry", r.Outputs[0].BrowseId, index == 0 ? quantity : 1, r, true, null), index++);
            return T("BookmarkChainBalance").GetMethod("PlanCraft")!.Invoke(null, [catalog, entries, 0, false, stock, null, null])!;
        }
        RecipeIngredient Hammer(float min = 0, bool retained = true) => new("hammer", isCatalyst: retained, minimumCondition: min);
        RecipeIngredient[] Conditions(Formula recipe) => (RecipeIngredient[])T("InputConditions")
            .GetMethod("ForRecipe", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [recipe])!;
        var plain = Recipe("plain", [new("paper"), new("water", isLiquid: true, minimumCondition: .8f)], new RecipeOutput("plain"));
        Check(Conditions(plain).Length == 0, "Liquids and unrestricted inputs do not add badges to the terminal or amount dialog.");
        var sheet = Recipe("graded-sheet", [new("ore", minimumCondition: .375f)], new RecipeOutput("graded-sheet"));
        var folded = Recipe("folded", [new("graded-sheet"), new("graded-sheet", minimumCondition: .5f), new("graded-sheet", minimumCondition: .8f),
            new("graded-sheet", minimumCondition: .8f), Hammer(.9f)], new RecipeOutput("folded"));
        Check(Conditions(folded).Select(i => (i.MinimumCondition, i.IsCatalyst)).SequenceEqual([(.5f, false), (.8f, false), (.9f, true)]),
            "The draft lists actual material and tool limits, suppressing identical repeats but not distinct grades.");
        foreach (int quantity in new[] { 1, 5 })
        {
            var order = Order(folded, quantity, new() { ["hammer"] = 1 }, sheet);
            var model = New("PlanPreviewModel", order, null);
            var materials = Rows(model, "Materials");
            var requests = Rows(model, "Nodes").Where(n => Prop<object>(n, "Role").ToString() == "Request").ToArray();
            string Item(object row) => Id(Prop<object>(row, "Amount"));
            object Material(string id) => materials.Single(row => Item(row) == id);
            var expected = new Dictionary<string, string?> { ["item:folded"] = null, ["item:graded-sheet"] = "≥50% / ≥80%",
                ["item:ore"] = "≥37.5%", ["item:hammer"] = "≥90%" };
            foreach (var rows in new[] { materials, requests })
            {
                Check(rows.Select(Item).ToHashSet().SetEquals(expected.Keys), "List and tree retain every order item.");
                foreach (var row in rows)
                    Check(Prop<string?>(row, "Condition") == expected[Item(row)],
                        $"Each {Item(row)} row should show its consuming slots' limits, including repeated producer branches.");
            }
            Check(Value(Material("item:graded-sheet"), "Craft") == 4 * quantity && Value(Material("item:ore"), "Missing") == 4 * quantity &&
                Value(Material("item:hammer"), "Stored") == 1, "Changing the order count scales consumables but not the retained tool.");
        }
        var rough = Recipe("rough", [], new RecipeOutput("hammer", condition: .4f));
        var mid = Recipe("mid", [Hammer(), Hammer()], new RecipeOutput("mid"));
        var target = Recipe("target", [Hammer(), Hammer(), new("mid")], new RecipeOutput("target"));
        Func<Formula, int, Dictionary<string, int>, Formula[], object>[] planners = [Order, Chain];
        foreach (var plan in planners)
        {
            object Run(Formula goal, int count, params Formula[] deps) => plan(goal, count, new(), deps);
            object Preview(object p) => New("PlanPreviewModel", p, null);
            object[] ToolRows(object p, string key) => Rows(p, key).Where(row => Id(row) == "item:hammer" && Tool(row)).ToArray();
            var p = Run(target, 5, mid, rough);
            Check(Rows(p, "Missing").Length == 0 && Prop<int>(Rows(p, "Steps").Single(s => Prop<Formula>(s, "Recipe") == rough), "Batches") == 1,
                "One produced hammer covers two slots in both upstream and downstream recipes over five batches.");
            Check(Prop<double>(ToolRows(p, "Inputs").Single(), "PlannedSupply") == 1 && !Rows(p, "Surplus").Any(s => Id(s) == "item:hammer"),
                "A reserved tool is not also free surplus.");
            Check(Rows(p, "Links").Count(l => Id(l) == "item:hammer" && Prop<int?>(l, "ConsumerEntryIndex") != null) == 2,
                "Exactly one producer edge per tool-consuming step, not per slot.");
            var stored = plan(target, 5, new() { ["hammer"] = 1 }, [mid, rough]);
            Check(Rows(stored, "Missing").Length == 0 && Rows(stored, "Steps").Length == 2 &&
                Value(Rows(Preview(stored), "Materials").Single(r => Tool(Prop<object>(r, "Amount"))), "Stored") == 1,
                "Both consumers reuse one stored copy; no tool production is scheduled.");
            var strict = Recipe("strict", [Hammer(), Hammer(.9f), Hammer(.9f)], new RecipeOutput("strict"));
            p = Run(strict, 7, rough);
            var missing = ToolRows(p, "Missing").Single();
            Check(Prop<double>(missing, "Quantity") == 1 && Prop<RecipeIngredient>(missing, "Ingredient").MinimumCondition == .9f,
                "The low-grade hammer covers only the loose slot; its two strict uses lack one suitable copy.");
            var preview = Preview(p);
            var status = Rows(Prop<object>(preview, "Status"), "Bottlenecks").Single();
            Check(Prop<double>(Rows(status, "DirectShortages").Single(), "Shortage") == 1 &&
                Value(Rows(preview, "Materials").Single(r => Tool(Prop<object>(r, "Amount"))), "Missing") == 1,
                "Plan, direct shortage and material list agree on one strict hammer missing.");
            var mixed = Recipe("mixed", [Hammer(), Hammer(), Hammer(retained: false), Hammer(retained: false)], new RecipeOutput("mixed"));
            p = Run(mixed, 3, rough);
            var requests = Rows(Preview(p), "Nodes").Where(n => Prop<object>(n, "Role").ToString() == "Request" && Id(Prop<object>(n, "Amount")) == "item:hammer").ToArray();
            Check(requests.Length == 2 && requests.Any(n => Tool(Prop<object>(n, "Amount")) && Value(n, "Craft") == 1) &&
                requests.Any(n => !Tool(Prop<object>(n, "Amount")) && Value(n, "Craft") == 6),
                "One reusable hammer and six destroyed hammers have distinct requests and exact source totals.");
            var mixedMaterials = Rows(Preview(p), "Materials").Where(r => Id(Prop<object>(r, "Amount")) == "item:hammer").ToArray();
            Check(mixedMaterials.Length == 2 && mixedMaterials.All(row => Value(row, "Craft") == (Tool(Prop<object>(row, "Amount")) ? 1 : 6)),
                "The bill assigns each produced hammer to its own use once, including same-ID tools and consumables.");
            catalog.RegisterItem(new CatalogItem("late-die", tags: ["die-tag"]));
            var left = Recipe("early", [new("", isCatalyst: true, requiredTag: "die-tag"), new("late-die", isCatalyst: true)], new RecipeOutput("early"));
            var right = Recipe("late", [], new RecipeOutput("late"), new RecipeOutput("late-die"));
            var joined = Recipe("join", [new("early"), new("late"), new("late-die", isCatalyst: true)], new RecipeOutput("join"));
            p = Run(joined, 1, left, right);
            Check(Rows(p, "Missing").Length == 0 && Rows(p, "Diagnostics").Length == 0 && Rows(p, "Steps").Select(s => Prop<Formula>(s, "Recipe")).SequenceEqual([right, left, joined]),
                "One later coproduct covers an earlier branch's two tools and the final recipe's own slot.");
            // These are generic slots, not a missing concrete tool with the same ID. Different
            // lookup strengths may share one bill, but the slots still describe their own tests.
            RecipeIngredient Cut(float amount, bool tool = true, string? ignore = null, float condition = 0) =>
                new("", amount, isCatalyst: tool, qualityId: "audit-cut", ignoredItemId: ignore, minimumCondition: condition);
            var lower = Cut(.2f); var higher = Cut(1);
            var upstream = Recipe("graded-intermediate", [higher], new RecipeOutput("graded-part"));
            var graded = Recipe("graded", [new("graded-part"), lower, lower, Cut(.2f, false)], new RecipeOutput("graded"));
            p = Run(graded, 4, upstream);
            var gradedTool = Rows(p, "Missing").Single(Tool);
            Check(Id(gradedTool) == higher.BrowseId && Prop<double>(gradedTool, "Quantity") == 1 &&
                Rows(p, "Missing").Any(s => !Tool(s) && Id(s) == lower.BrowseId && Prop<double>(s, "Quantity") == 4),
                "Use the strictest quality in the shared bill, without folding in a destroyed quality slot.");
            var gradedPreview = Preview(p);
            var gradedStatus = Prop<object>(gradedPreview, "Status");
            var blocked = (IEnumerable)gradedStatus.GetType().GetMethod("BlockedStepsFor", Members, null, [gradedTool.GetType()], null)!.Invoke(gradedStatus, [gradedTool])!;
            Check(blocked.Cast<object>().Count() == 2 && Rows(gradedPreview, "Nodes").Where(n => Prop<object>(n, "Role").ToString() == "Request")
                .Select(n => Prop<object>(n, "Amount")).Where(Tool).Select(Id).Order().SequenceEqual(new[] { lower.BrowseId, higher.BrowseId }.Order()),
                "The bill links both blocked consumers and the tree retains each step's own threshold.");
            catalog.RegisterItem(new CatalogItem("blade-a", qualities: [new CraftingQuality("audit-cut", 2)]));
            catalog.RegisterItem(new CatalogItem("blade-b", qualities: [new CraftingQuality("audit-cut", .5f)]));
            var incompatible = Recipe("excluded-tools", [higher, Cut(.2f, ignore: "blade-a")], new RecipeOutput("excluded-tools"));
            Check(Rows(Run(incompatible, 5), "Missing").Where(Tool).Sum(s => Prop<double>(s, "Quantity")) == 2,
                "A low slot excluding the only high-strength tool cannot share its missing copy.");
            var damaged = new RecipeIngredient("clamp", isCatalyst: true);
            typeof(RecipeIngredient).GetProperty("NoMaxCondition", Members)!.SetValue(damaged, true);
            var full = new RecipeIngredient("clamp", isCatalyst: true, minimumCondition: 1);
            var clamps = Recipe("clamps", [], new RecipeOutput("clamp", condition: .4f), new RecipeOutput("clamp", condition: 1));
            var bothGrades = Recipe("both-grades", [damaged, full, damaged, full], new RecipeOutput("both-grades"));
            p = Run(bothGrades, 3, clamps);
            Check(Conditions(bothGrades).SequenceEqual([damaged, full]) &&
                Prop<string>(Rows(Preview(p), "Materials").Single(r => Tool(Prop<object>(r, "Amount"))), "Condition") == "<99.1% / ≥100%",
                "A non-full and a full tool retain both requirements in the same summary.");
            var copies = Rows(p, "Inputs").Single(s => Id(s) == "item:clamp");
            Check(Rows(p, "Missing").Length == 0 && Prop<double>(copies, "PlannedSupply") == 2 && Rows(p, "Surplus").Length == 0,
                "Two mutually incompatible tool conditions need two real copies; repeating each never needs four.");
            if (plan.Method == planners[0].Method)
            {
                catalog.RegisterItem(new CatalogItem("a-cutter", qualities: [new CraftingQuality("shape")]));
                catalog.RegisterItem(new CatalogItem("z-multi", qualities: [new CraftingQuality("shape"), new CraftingQuality("press")]));
                var cutter = Recipe("make-cutter", [new("sheet")], new RecipeOutput("a-cutter"));
                var multi = Recipe("make-multi", [new("a-cutter")], new RecipeOutput("z-multi"));
                var shape = Recipe("shape-part", [new("", isCatalyst: true, qualityId: "shape")], new RecipeOutput("shape-part"));
                var press = Recipe("press-result", [new("shape-part"), new("", isCatalyst: true, qualityId: "press")], new RecipeOutput("press-result"));
                p = Run(press, 8, cutter, multi, shape);
                Check(Rows(p, "Steps").Select(s => Prop<Formula>(s, "Recipe")).SequenceEqual([cutter, multi, shape, press]) &&
                    Prop<double>(Rows(p, "Missing").Single(), "Quantity") == 1 && Rows(p, "Inputs").Where(Tool).All(s => Id(s) == "item:z-multi"),
                    "Two encoded tools and no stock: make one cutter as consumed material, and reserve only the reusable multi-tool across both levels.");
            }
            var waitForSeed = Recipe("wait-seed", [new("loop-die", isCatalyst: true)], new RecipeOutput("loop-part"));
            var cycle = Recipe("loop", [new("loop-part")], new RecipeOutput("loop"), new RecipeOutput("loop-die"));
            p = Run(cycle, 1, waitForSeed);
            Check(Rows(p, "Missing").Any(s => Id(s) == "item:loop-die" && Tool(s) && Prop<double>(s, "Quantity") == 1),
                "A consumer blocked on its producer cannot lend its future coproduct back to that producer.");
            p = plan(cycle, 1, new() { ["loop-die"] = 1 }, [waitForSeed]);
            Check(Rows(p, "Missing").Length == 0 && Rows(p, "Diagnostics").Length == 0, "A genuine seed unblocks the upstream recipe.");
            var self = Recipe("self", [new("seed", isCatalyst: true)], new RecipeOutput("self"), new RecipeOutput("seed"));
            p = Run(self, 4);
            Check(Rows(p, "Missing").Any(s => Id(s) == "item:seed" && Prop<double>(s, "Quantity") == 1) &&
                !Rows(p, "Links").Any(l => Prop<int?>(l, "ConsumerEntryIndex") != null && Prop<int?>(l, "ProducerEntryIndex") == Prop<int?>(l, "ConsumerEntryIndex")),
                "A recipe must not use its own future coproduct as a starter tool.");
            p = plan(self, 4, new() { ["seed"] = 1 }, []);
            Check(Rows(p, "Missing").Length == 0 && Rows(p, "Diagnostics").Length == 0, "A carried seed breaks the loop.");

        }
    }
}
