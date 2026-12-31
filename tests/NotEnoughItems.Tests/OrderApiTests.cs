using System.Reflection;
using System.Runtime.CompilerServices;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class OrderApiTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    internal static void Run()
    {
        const string id = "item:panel";
        const string liquid = "liquid:water";
        bool Rejected(string? output, int count, string expected) =>
            !OrderApi.TryRequestOrder(output, count, out string? reason) && reason == expected &&
            !OrderApi.TryOpenOrderQuantity(output, count, out reason) && reason == expected &&
            !OrderApi.TryOpenOrder(output, count, out reason) &&
            reason == (expected is "missing_pattern" or "unresolved_pattern" ? "no_producer" : expected);
        bool NoPreview(string? output, int count, string expected) =>
            !OrderApi.TryPreviewOrder(output, count, out var plan, out var reason) && reason == expected &&
            plan == null && OrderApi.PreviewOrder(output, count) == null;
        Check(OrderApi.ApiVersion == 1 && OrderApi.MaximumQuantity == 9999 && !OrderApi.IsAvailable &&
            OrderApi.GetPatterns().Count == 0 && NoPreview(id, 1, "unavailable") && Rejected(id, 1, "unavailable"),
            "Optional callers can probe before NEI is enabled.");

        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"nei-order-api-{Guid.NewGuid():N}"));
        var plugin = RuntimeHelpers.GetUninitializedObject(typeof(Plugin));
        var type = typeof(OrderApi).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var config = new BepInEx.Configuration.ConfigFile(Path.Combine(root.FullName, "test.cfg"), false) { SaveOnConfigSet = false };
        var window = Activator.CreateInstance(type, Instance, null, [plugin, config, root.FullName], null)!;
        FieldInfo Field(string name) => type.GetField(name, Instance)!;
        object? Get(string name) => Field(name).GetValue(window);
        bool Back() => type.GetMethod("BackOrderTerminal", Instance)!.Invoke(window, null) is true;
        string? block = "surface_unavailable";
        var plans = new List<OrderPlan>();
        var cancelled = new List<(string, int)>();
        bool reentryBlocked = false;
        void OnPreview(OrderPlan plan)
        {
            plans.Add(plan);
            reentryBlocked = Rejected(id, 1, "busy");
        }
        void OnCancel(string product, int units)
        {
            cancelled.Add((product, units));
            reentryBlocked = Rejected(id, 1, "busy");
        }
        static void ThrowingHandler(OrderPlan _) => throw new InvalidOperationException("subscriber failure");
        try
        {
            var catalog = new Catalog();
            var fixture = new RecipePatternLibrary(root.FullName);
            var recipe = new Formula("press", "demo", [new("sheet", 3)], [new("panel", 2)], source: "fixture");
            var water = new Formula("filter", "demo", [new("filter")], [new("water", 100, isLiquid: true)], source: "fixture");
            catalog.RegisterRecipe(recipe);
            catalog.RegisterRecipe(water);
            Check(fixture.TrySave(recipe, id, out _) && fixture.TrySave(water, liquid, out _), "Encode the fixtures in isolation.");
            var library = Field("_orderPatterns").FieldType.GetMethod("ReadSnapshot", Static)!.Invoke(null, [root.FullName]);
            Field("_orderPatterns").SetValue(window, library);
            Field("_catalog").SetValue(window, catalog);
            string path = Path.Combine(root.FullName, "patterns.json");
            string saved = File.ReadAllText(path);
            typeof(OrderApi).GetMethod("Attach", Static)!.Invoke(null, [window, (Func<string?>)(() => block)]);
            OrderApi.OrderPreviewed += ThrowingHandler;
            OrderApi.OrderPreviewed += OnPreview;
            OrderApi.OrderCancelled += OnCancel;
            var panel = OrderApi.GetPatterns().Single(p => p.OutputId == id);
            Check(OrderApi.IsAvailable && panel is
                { OutputId: id, Source: "fixture", RecipeId: "press", ResolvedRecipeId: "press", IsOrderable: true }, "Resolved pattern snapshot.");
            bool offThread = false;
            var thread = new Thread(() => offThread = !OrderApi.IsAvailable && OrderApi.GetPatterns().Count == 0 &&
                NoPreview(id, 1, "unavailable") && Rejected(id, 1, "unavailable"));
            thread.Start();
            thread.Join();
            Check(offThread, "Do not touch Unity from another thread.");
            foreach (string? invalid in new[] { null, "", "item: ", "tag:plate", "panel" })
                Check(Rejected(invalid, 1, "invalid_output") && NoPreview(invalid, 1, "invalid_output"), "Invalid typed ID.");
            foreach (int count in new[] { -1, 0, 10000, int.MaxValue })
                Check(Rejected(id, count, "invalid_quantity") && NoPreview(id, count, "invalid_quantity"), "Invalid units.");
            Check(Rejected(id, 1, "surface_unavailable"), "The host controls review availability.");
            block = "player_unavailable";
            Check(Rejected(id, 1, "player_unavailable"), "Both requests need an available player.");
            block = null;
            Check(library!.GetType().GetMethod("TrySetManualOnly", Instance)!.Invoke(library, [id, true, null]) is true &&
                OrderApi.GetPatterns().Single(p => p.OutputId == id) is { ManualOnly: true, IsOrderable: false, ResolvedRecipeId: "press" } &&
                !panel.ManualOnly && NoPreview(id, 1, "manual_only") && Rejected(id, 1, "manual_only") &&
                Get("_orderMode") is false && plans.Count == 0, "Manual patterns are visible but cannot open either API draft.");
            Check(type.GetMethod("BeginOrderDraft", Instance)!.Invoke(window, [id, "middle"])?.ToString() == "ManualOnly" &&
                Get("_orderProduct") == null && Get("_awaitingOrderPattern") == null &&
                library.GetType().GetMethod("TrySetManualOnly", Instance)!.Invoke(library, [id, false, null]) is true,
                "Middle click cannot redirect to the encoder or quantity selector for a manual pattern.");
            Check(Rejected("liquid:panel", 1, "missing_pattern") && NoPreview("liquid:panel", 1, "missing_pattern") &&
                Get("_open") is false && Get("_orderMode") is false, "Do not substitute a solid or open the recipe chooser.");
            var preview = OrderApi.PreviewOrder(" ITEM:PANEL ", 3)!;
            Check(preview is { TotalBatches: 2, StartBlockEntryIndex: -1 } &&
                preview.Results.Single() is { ItemId: id, Quantity: 3, PlannedSupply: 3 } &&
                preview.Surplus.Single() is { ItemId: id, Quantity: 1 } &&
                preview.Links.Single(l => l.ConsumerEntryIndex == null).ProducerEntryIndex == preview.Steps.Single().EntryIndex &&
                preview.Materials.Single(m => m.ItemId == id) is { Craft: 4, Batches: 2, RecipeId: "press" } &&
                preview.Materials.Single(m => m.ItemId == "item:sheet").Missing == 6 &&
                ((IList<OrderMaterial>)preview.Materials).IsReadOnly && ((IList<OrderLink>)preview.Links).IsReadOnly &&
                ((IList<OrderDiagnostic>)preview.DiagnosticDetails).IsReadOnly, "Reservations, gross yield and bill are distinct snapshots.");
            Check(preview is { OutputId: id, Quantity: 3, StartBlock: "missing_materials" } &&
                preview.Steps.Single() is { RecipeId: "press", Batches: 2 } &&
                preview.ExternalShortages.Single() is { ItemId: "item:sheet", Quantity: 6 } &&
                ((IList<OrderStep>)preview.Steps).IsReadOnly && ((IList<OrderAmount>)preview.Steps[0].Inputs).IsReadOnly &&
                Get("_orderMode") is false && Get("_orderPlan") == null && plans.Count == 0, "Preview is detached and silent.");
            Check(OrderApi.TryRequestOrder(id, 3, out string? reason) && reason == null && plans.Single().Quantity == 3 &&
                plans[0].Materials.Single(m => m.ItemId == id).Craft == 4 && plans[0].TotalBatches == preview.TotalBatches &&
                reentryBlocked && Get("_orderMode") is true && Get("_orderPage")!.ToString() == "Plan" &&
                Get("_orderAmount") is "3" && Get("_producing") is false, "Request opens review; a bad subscriber cannot start or prevent it.");
            var draft = Get("_orderPlan");
            Check(Rejected(id, 9, "busy") && OrderApi.PreviewOrder(id, 9)!.Quantity == 9 && ReferenceEquals(draft, Get("_orderPlan")),
                "A second request or query cannot replace a live draft.");
            reentryBlocked = false;
            type.GetMethod("CancelOrderPlan", Instance)!.Invoke(window, [id, 3, false]);
            Check(cancelled.Single() == (id, 3) && Get("_orderMode") is false && reentryBlocked,
                "Explicit cancel closes review without allowing its subscribers to reopen either page.");

            plans.Clear();
            cancelled.Clear();
            Check(OrderApi.TryOpenOrderQuantity(panel.OutputId, out reason) && reason == null &&
                Get("_orderMode") is true && Get("_orderPage")!.ToString() == "Amount" && Get("_orderProduct") is id &&
                Get("_orderAmount") is "1" && Get("_focusOrderAmount") is true && Get("_orderPlan") == null &&
                Get("_producing") is false && plans.Count == 0, "An encoded item opens the focused editor at one, without review.");
            Check(Back() && Get("_orderPage")!.ToString() == "Library" && cancelled.Count == 0,
                "Leaving quantity selection is not cancelling a plan.");
            Check(OrderApi.TryOpenOrderQuantity(" LIQUID:WATER ", OrderApi.MaximumQuantity, out reason) && reason == null &&
                Get("_orderPage")!.ToString() == "Amount" && Get("_orderProduct") is liquid && Get("_selectedPattern") is liquid &&
                Get("_orderAmount") is "9999" && Get("_focusOrderAmount") is true && Get("_orderPlan") == null && plans.Count == 0,
                "The terminal also accepts a prefilled mL target from its home page.");
            Field("_orderAmount").SetValue(window, "250");
            Check(Rejected(id, 1, "busy") && Get("_orderAmount") is "250" && Get("_orderProduct") is liquid && plans.Count == 0,
                "Neither request can overwrite the player's edit.");
            // The two actions behind Next, without requiring a Unity repaint.
            type.GetMethod("RefreshOrderPlan", Instance)!.Invoke(window, [liquid, 250]);
            type.GetMethod("ShowOrderReview", Instance)!.Invoke(window, [liquid, 250]);
            Check(plans.Single() is { OutputId: liquid, Quantity: 250 } && plans[0].Steps.Single().Batches == 3 &&
                Get("_orderPage")!.ToString() == "Plan" && Get("_producing") is false && Back() && Get("_orderAmount") is "250",
                "Next previews the edited units once and Back preserves them, without starting crafting.");
            type.GetMethod("ResetView", Instance)!.Invoke(window, null);
            catalog.ClearSource("fixture");
            Check(OrderApi.GetPatterns().All(p => !p.IsOrderable && p.ResolvedRecipeId == null) && NoPreview(id, 1, "unresolved_pattern") &&
                Rejected(id, 1, "unresolved_pattern") && Get("_orderMode") is false && preview.Steps.Single().RecipeId == "press" &&
                File.ReadAllText(path) == saved, "A stale formula cannot open a draft or mutate an old snapshot or disk.");

            plans.Clear();
            catalog.RegisterRecipe(new Formula("replacement", "demo", [], [new("panel", 4)], source: "fixture"));
            Check(!OrderApi.TryRequestOrder(id, 2, out reason) && reason == "unresolved_pattern" &&
                !OrderApi.TryOpenOrderQuantity(id, out reason) && reason == "unresolved_pattern" &&
                OrderApi.TryOpenOrder(id, out reason) && reason == null && Get("_awaitingOrderPattern") is id &&
                Get("_orderAmount") is "1" && File.ReadAllText(path) == saved, "Only interactive orders can ask to replace a stale pattern.");
            type.GetMethod("ResetView", Instance)!.Invoke(window, null);
            catalog.RegisterRecipe(recipe);
            const string sheet = "item:sheet";
            var roll = new Formula("roll", "demo", [new("ore", minimumCondition: .4f)], [new("sheet", 2)], source: "fixture");
            catalog.RegisterRecipe(roll);
            Check(!OrderApi.TryOpenOrderQuantity(sheet, out reason) && reason == "missing_pattern" &&
                OrderApi.TryOpenOrder(" item:sheet ", 11, out reason) && reason == null && Get("_open") is true &&
                Get("_item") is sheet && Get("_awaitingOrderPattern") is sheet && Get("_usage") is false &&
                Rejected(id, 1, "busy") && File.ReadAllText(path) == saved && plans.Count == 0,
                "Choosing a producer must neither overwrite a draft nor silently encode even the only recipe.");
            var active = Get("_orderPatterns")!;
            Check(active.GetType().GetMethod("TrySave", Instance)!.Invoke(active, [roll, sheet, null]) is true, "Simulate explicit encoding.");
            type.GetMethod("FinishPatternEncoding", Instance)!.Invoke(window, [sheet, true]);
            Check(Get("_open") is false && Get("_orderPage")!.ToString() == "Amount" && Get("_orderAmount") is "11" &&
                Get("_orderProduct") is sheet && Get("_orderPlan") == null && Get("_producing") is false && plans.Count == 0 && Back(),
                "Explicit encoding resumes the suggested quantity without calculating a plan.");
            Check(OrderApi.TryOpenOrder(id, 3, out reason) && reason == null && Get("_orderAmount") is "3" &&
                Get("_orderPage")!.ToString() == "Amount" && Get("_returnToOrderTerminal") is true && plans.Count == 0,
                "Resolved interactive requests open quantity directly and remember the terminal home page.");
            Check(OrderApi.TryPreviewOrder(id, 3, out var chain, out reason) && reason == null &&
                chain is { TotalBatches: 5, StartBlock: "missing_materials" } && chain.Steps.Count == 2 &&
                chain.Steps[0].Inputs.Single() is { BillItemId: "item:ore", MinimumCondition: .4f, NetQuantity: 3 } &&
                chain.Links.Any(l => l.ItemId == sheet && l.Quantity == 6 && l.ProducerEntryIndex == chain.Steps[0].EntryIndex &&
                    l.ConsumerEntryIndex == chain.Steps[1].EntryIndex) && Get("_orderAmount") is "3" && plans.Count == 0,
                "Preview links are keyed by route entry, not step position, and do not replace an editor.");
        }
        finally
        {
            OrderApi.OrderPreviewed -= ThrowingHandler;
            OrderApi.OrderPreviewed -= OnPreview;
            OrderApi.OrderCancelled -= OnCancel;
            typeof(OrderApi).GetMethod("Detach", Static)!.Invoke(null, [window]);
            root.Delete(true);
        }
        Check(!OrderApi.IsAvailable && Rejected(id, 1, "unavailable"), "Detached plugin is unavailable.");
    }
}
