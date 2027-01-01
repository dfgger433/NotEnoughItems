using System.Reflection;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class OrderDiagnosticsTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static Type Model(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static object? Call(object obj, string method, params object?[] args) => obj.GetType().GetMethod(method, Instance)!.Invoke(obj, args);
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    internal static void Run()
    {
        // Set the sink on the built plugin, NOT the source-linked test assembly's diagnostics.
        var setSink = Model("NeiDiagnostics").GetMethod("SetSink", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Action<Action<string>?>>();
        var dir = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"nei-order-debug-{Guid.NewGuid():N}"));
        try
        {
            const string target = "item:panel", privateText = "private-text-must-not-appear";
            var config = new BepInEx.Configuration.ConfigFile(Path.Combine(dir.FullName, "test.cfg"), false) { SaveOnConfigSet = false };
            var window = Activator.CreateInstance(Model("NeiWindow"), Instance, null, [null, config, dir.FullName], null)!;
            var patterns = Activator.CreateInstance(Model("RecipePatternLibrary"), Instance, null, [dir.FullName], null)!;
            var catalog = new Catalog();
            void Encode(Formula recipe)
            {
                catalog.RegisterRecipe(recipe);
                Check((bool)Call(patterns, "TrySave", recipe, recipe.Outputs[0].BrowseId, null)!, "Encode the real diagnostic fixture.");
            }
            RecipeIngredient Cut(float grade) => new("", grade, isCatalyst: true, qualityId: "cut", minimumCondition: .9f,
                ignoredItemId: "scrap", displayName: privateText);
            Encode(new Formula("press", "demo", [Cut(.2f), Cut(1), Cut(1), new("sheet", 2)], [new("panel")], name: privateText));
            Encode(new Formula("overflow", "demo", [new("huge", 50_000_000)], [new("overflow")]));
            Encode(new Formula("many", "demo", Enumerable.Range(0, 36).Select(i => new RecipeIngredient("tool-" + i, isCatalyst: true)), [new("many")]));
            Field("_catalog").SetValue(window, catalog);
            Field("_orderPatterns").SetValue(window, patterns);
            Field("_patternSearch").SetValue(window, privateText);
            Field("_orderAmount").SetValue(window, privateText); // Only the validated integer belongs in a log.
            FieldInfo Field(string name) => window.GetType().GetField(name, Instance)!;
            void Preview(string id = target, int quantity = 3) => Call(window, "RefreshOrderPlan", id, quantity);
            object? Cancel(bool shift, string id = target, int quantity = 3) => Call(window, "CancelOrderPlan", id, quantity, shift);
            var lines = new List<string>();
            bool leaked = false;
            setSink(line =>
            {
                lines.Add(line);
                leaked |= line.Contains(privateText, StringComparison.Ordinal) || line.Contains(dir.Name, StringComparison.Ordinal);
            });
            Preview();
            const string ctx = "target=\"item:panel\" quantity=3";
            bool Has(params string[] parts) => lines.Any(line => parts.All(part => line.Contains(part, StringComparison.Ordinal)));
            string[] Detail(string kind) => lines.SelectMany(line => line.Split('\n')).Where(line => line.Contains(" kind=" + kind + " ")).ToArray();
            Check(Has("[order.plan] phase=preview " + ctx, "steps=1 batches=3", "missing=2 diagnostics=3", "reason=missing_materials"),
                "The preview action logs counts from the actual plan.");
            Check(Detail("step").Single().Contains(ctx + " kind=step index=0 entry=0 recipe=\"press\" batches=3") &&
                Detail("missing").Any(r => r.Contains("item=\"item:sheet\" units=6")) &&
                Detail("missing").Any(r => r.Contains("item=\"quality:cut:item:1\" units=1 tool=True requirement=True")) &&
                Detail("diagnostic").All(r => r.Contains(ctx) && r.Contains("code=RequirementUnresolved entry=0")) && Detail("diagnostic").Length == 3,
                "Shortages, execution order and diagnostic codes retain the order identity and real quantities.");
            string weak = Detail("tool_slot").Single(r => r.Contains("slot=0 "));
            Check(Detail("tool_slot").Length == 3 && weak.Contains(ctx) && weak.Contains("item=\"quality:cut:item:0.2\" bill_id=\"quality:cut:item:1\"") &&
                weak.Contains("stored=0 planned=0 missing=1") && weak.Contains("slot_amount=0.2 min_condition=0.9") && weak.Contains("ignored_item=\"scrap\""),
                "Missing reusable slots retain their own predicates, the shared bill, and their actual supply.");

            lines.Clear();
            Check(!(bool)Call(window, "ConfirmOrderPlan", target, 3, Field("_orderPlan").GetValue(window))! &&
                Has("[order.plan] phase=confirm " + ctx) && Has("[order.start] phase=rejected " + ctx, "stage=review reason=missing_materials") &&
                !Has("phase=handoff"), "Reconfirmation computes a fresh plan and records its real refusal before any native handoff.");
            lines.Clear();
            Check(Cancel(false) == null && Has("[order.cancel] phase=cancel " + ctx, "bookmarks=not_requested") && !Has("[order.plan]"),
                "Plain cancel logs its result without evaluating another plan.");
            foreach (string expected in new[] { "Changed", "Unchanged" })
            {
                lines.Clear();
                Check(Cancel(true)?.ToString() == expected && Has("[order.plan] phase=shiftcancel " + ctx) &&
                    Has("[order.cancel] phase=shiftcancel " + ctx, "bookmarks=" + expected + " plan_kept=False"),
                    "The bookmark outcome must come from the real fresh-stock sync, including idempotent saves.");
            }
            Check(Cancel(true, "item:absent")?.ToString() == "Changed" && Has("[order.cancel]", "target=\"item:absent\" quantity=3",
                    "bookmarks=Changed", "group_concrete_rows=0 group_requirement_rows=0"),
                "An unmet root output bookmarks only the target, with no invented shortage rows.");
            Check(Cancel(true, "item:overflow")?.ToString() == "NoCapacity" && Has("[order.cancel]", "target=\"item:overflow\" quantity=3", "bookmarks=NoCapacity plan_kept=True"),
                "A full shopping list stays open and the log reports that distinction.");
            Call(window, "StartPatternOrder", "item:overflow", 3, Field("_orderPlan").GetValue(window), Field("_orderRoute").GetValue(window));
            Check(Has("[order.start] phase=rejected target=\"item:overflow\" quantity=3", "stage=start reason=terminal_hidden"),
                "The final guard reports a hidden terminal without invoking native crafting.");
            Check(!leaked, "Search/draft/display text and paths do not belong in order diagnostics.");

            lines.Clear();
            Preview("item:many", 7);
            Check(Has("[order.plan]", "target=\"item:many\" quantity=7", "missing=36") && Detail("missing").Length == 16 &&
                Detail("tool_slot").Length == 16 && Detail("step").Length == 1, "Large bills have independent bounded samples without hiding the executed step.");

            Call(window, "ClearOrderPlan");
            Field("_orderProduct").SetValue(window, target);
            Field("_orderAmount").SetValue(window, "3");
            object Queue()
            {
                Call(window, "QueueOrder", target, 3, "preview");
                return Field("_pendingOrder").GetValue(window)!;
            }
            var cancelled = Queue();
            Check(ReferenceEquals(cancelled, Queue()), "Repeated clicks cannot enqueue competing previews.");
            Call(window, "StopPlanning");
            var pending = Queue();
            var done = pending.GetType().GetField("Done", Instance)!;
            Check(SpinWait.SpinUntil(() => (bool)done.GetValue(pending)!, TimeSpan.FromSeconds(10)), "The detached preview finishes.");
            Call(window, "CompletePlanning", cancelled);
            Check(Field("_orderPlan").GetValue(window) == null && Field("_pendingOrder").GetValue(window) == pending,
                "Neither the worker nor the abandoned request may advance the UI.");
            lines.Clear();
            Call(window, "CompletePlanning", pending);
            Check(Has("[order.plan] phase=preview " + ctx, "missing=2 diagnostics=3") && Has("[order.timing]", "elapsed_ms="),
                "Publishing on the UI thread reproduces the synchronous allocation and reports its duration.");
            var approved = Field("_orderPlan").GetValue(window);
            Call(window, "QueueOrder", target, 3, "preview");
            Check(Has("[order.timing]", "reuse=True") && ReferenceEquals(approved, Field("_orderPlan").GetValue(window)),
                "An unchanged input snapshot reuses the completed plan without a second worker.");
            var cached = Field("_lastOrderInputs").GetValue(window)!;
            var next = Activator.CreateInstance(cached.GetType(), Instance, null, [window, target, 3, cached], null)!;
            Call(next.GetType().GetField("Carried", Instance)!.GetValue(next)!, "AddSolid", "item:sheet", 1f);
            Check(!(bool)Call(next, "Matches", cached)!, "A reused preview still checks the original material dependencies on the next click.");
            catalog.RegisterItem(new CatalogItem("knife", qualities: [new CraftingQuality("cut", 1)]));
            Check(Queue() != null, "Catalog refresh invalidates the allocation even with the same product and quantity.");
            Call(window, "ClearOrderPlan");
            catalog.RegisterItem(new CatalogItem("axe", qualities: [new CraftingQuality("cut", 1)]));
            VerifyOrderStock(window, target);
            setSink(null);
            int count = lines.Count;
            Preview(); Cancel(false);
            Check(lines.Count == count, "Turning off diagnostics suppresses subsequent real plan and cancel actions.");
        }
        finally { setSink(null); dir.Delete(true); }
    }

    private static void VerifyOrderStock(object window, string target)
    {
        var inputs = window.GetType().GetNestedType("OrderInputs", BindingFlags.NonPublic)!;
        var job = window.GetType().GetNestedType("PlanningJob", BindingFlags.NonPublic)!;
        object Snapshot(object? previous, float food, float knife, float[] sheets, bool nearby = false)
        {
            var snapshot = Activator.CreateInstance(inputs, Instance, null, [window, target, 3, previous], null)!;
            var carried = inputs.GetField("Carried", Instance)!.GetValue(snapshot)!;
            Call(carried, "AddSolid", "item:food", food);
            Call(nearby ? inputs.GetField("Nearby", Instance)!.GetValue(snapshot)! : carried, "AddSolid", "item:knife", knife);
            foreach (float condition in sheets) Call(carried, "AddSolid", "item:sheet", condition);
            return snapshot;
        }

        var before = Snapshot(null, .7f, .95f, [.8f, 1, 1, 1, 1, 1]);
        var pending = Activator.CreateInstance(job, Instance, null, [before, "confirm"], null)!;
        _ = Call(pending, "RunAsync");
        Check(SpinWait.SpinUntil(() => (bool)job.GetField("Done", Instance)!.GetValue(pending)!, TimeSpan.FromSeconds(10)) &&
            job.GetField("Plan", Instance)!.GetValue(pending) != null, "The confirmation fixture must finish planning.");
        bool Matches(object current) => (bool)Call(current, "Matches", before)!;
        Check(Matches(Snapshot(before, .6999f, .95f, [.8f, 1, 1, 1, 1, 1])),
            "An unrelated perishable ticking during confirmation must not invalidate the order.");
        Check(Matches(Snapshot(before, .7f, .9499f, [.7999f, 1, 1, 1, 1, 1])),
            "Natural decay above the relevant conditions does not change eligibility or allocation.");
        var alternative = Snapshot(before, .7f, .95f, [.8f, 1, 1, 1, 1, 1]);
        Call(inputs.GetField("Carried", Instance)!.GetValue(alternative)!, "AddSolid", "item:axe", 1f);
        Check(!Matches(alternative), "A previously absent candidate can change the selected material.");
        Check(Matches(Snapshot(before, .7f, .95f, [1, 1, 1, 1, 1, .8f])),
            "Discovery order of equal stock cannot affect the sorted planner inventory.");
        Check(!Matches(Snapshot(before, .7f, .89999f, [.8f, 1, 1, 1, 1, 1])),
            "A flexible tool dropping below the slot minimum must invalidate the order.");
        Check(!Matches(Snapshot(before, .7f, .95f, [.8f, 1, 1, 1, 1])),
            "Losing a required material must invalidate the order.");
        Check(!Matches(Snapshot(before, .7f, .95f, [.8f, 1, 1, 1, 1, 1], nearby: true)),
            "Moving a tool from carried to nearby must still invalidate the stock snapshot.");
    }
}
