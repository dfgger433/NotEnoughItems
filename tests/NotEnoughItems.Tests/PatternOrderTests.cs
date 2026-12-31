using System.Collections;
using System.Reflection;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class PatternOrderTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Type Library = PluginType("RecipePatternLibrary");
    private static readonly MethodInfo Planner = PluginType("PatternOrderPlanner").GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
        .Single(m => m.Name == "Plan" && m.GetParameters().Length == 7);

    internal static void Run()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "nei-patterns-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Verify(directory);
            VerifyRepairs(Directory.CreateDirectory(Path.Combine(directory, "repair")).FullName);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void VerifyRepairs(string directory)
    {
        var items = Item.GlobalItems; var pool = ItemLootPool.pool;
        var recipes = Recipes.recipes; var language = Locale.currentLang;
        try
        {
            Locale.currentLang = new Language();
            Item.SetupItems();
            Recipes.SetUpRecipes();
            var catalog = new Catalog();
            var library = Activator.CreateInstance(Library, Members, null, [directory], null)!;
            const string board = "item:circuitboard", product = "item:repair-audit";
            var repair = catalog.GetRecipesProducing(board).Single(r => r.IsNative && r.IsRepair);
            var consumer = new Formula("repair-audit", "test", [new("circuitboard", minimumCondition: .9f)], [new("repair-audit")]);
            catalog.RegisterRecipe(consumer);
            Check((bool)Call(library, "TrySave", repair, board, null)! && (bool)Call(library, "TrySave", consumer, product, null)!,
                "Encode a native circuit board repair and a consumer requiring 90% condition.");
            Dictionary<string, int> Stock(params float[] conditions)
            {
                var stock = (Dictionary<string, int>)Activator.CreateInstance(PluginType("CraftStock"), nonPublic: true)!;
                foreach (var value in conditions) Call(stock, "AddSolid", board, value);
                stock["item:bundleofwires"] = 4;
                return stock;
            }
            var balance = PluginType("BookmarkChainBalance");
            var entry = PluginType("BookmarkChainBalanceEntry");
            var select = PluginType("NativeCraftSelection").GetMethod("CanUseForRepair", BindingFlags.NonPublic | BindingFlags.Static)!;
            foreach (bool pattern in new[] { true, false })
            {
                object Plan(int quantity, Dictionary<string, int> stock, Dictionary<string, int>? nearby = null,
                    bool direct = false, bool topUp = false)
                {
                    if (pattern) return Planner.Invoke(null, [catalog, library, direct ? board : product, quantity, stock, null, nearby])!;
                    var entries = Array.CreateInstance(entry, direct ? 1 : 2);
                    entries.SetValue(Activator.CreateInstance(entry, [board, direct ? quantity : 1, repair, true, null]), 0);
                    if (!direct) entries.SetValue(Activator.CreateInstance(entry, [product, quantity, consumer, true, null]), 1);
                    return balance.GetMethod("PlanCraft")!.Invoke(null, [catalog, entries, null, topUp, stock, null, nearby])!;
                }
                object[] Repairs(object plan) => Rows(plan, "Steps").Where(s => Prop<Formula>(s, "Recipe").Id == repair.Id).ToArray();
                bool Ready(object plan) => Rows(plan, "Missing").Length == 0 && Rows(plan, "Diagnostics").Length == 0;
                foreach (float value in new[] { .9f, .95f, 1f })
                {
                    var sufficient = Plan(1, Stock(value, .3f));
                    Check(Ready(sufficient) && Repairs(sufficient).Length == 0, "Use a sufficient board directly, including exactly 90%.");
                }
                var mixed = Plan(3, Stock(.95f), Stock(.35f, .35f));
                var step = Repairs(mixed).Single();
                Check(Ready(mixed) && Prop<int>(step, "Batches") == 2 && Rows(mixed, "Steps")[0] == step,
                    "Two equally damaged nearby copies need two repairs before the consumer, not three.");
                var target = Prop<RecipeIngredient>(Rows(step, "Inputs").Single(i => Prop<string>(i, "ItemId") == board), "Ingredient");
                bool Eligible(int slot, float condition) => (bool)select.Invoke(null, [repair.NativeRecipe!.items[slot], target, condition])!;
                Check(!Eligible(0, .95f) && !Eligible(0, .9f) && Eligible(0, MathF.BitDecrement(.9f)) && Eligible(1, 1f),
                    "Live selection must skip an already usable board, never the wire, and recheck the strict threshold.");
                Check(!Ready(Plan(2, Stock(.3f))) && Repairs(Plan(1, Stock())).Length == 0,
                    "A repaired output is not another damaged input and no new board can be made from wire alone.");
                var full = Plan(1, Stock(.991f, 1f), direct: true);
                Check(!Ready(full) && Ready(Plan(1, Stock(.99f), direct: true)),
                    "Direct repairs use the native damaged-only bound, not a previous consumer's threshold.");
                if (pattern)
                    Check(Repairs(full).Length == 0 && !Rows(full, "Inputs").Any(i => Prop<string>(i, "ItemId") == "item:bundleofwires"),
                        "No damaged input means no repair step or spare wires in the order.");
                else
                    Check(Repairs(Plan(2, Stock(1f, .4f), direct: true, topUp: true)).Length == 1,
                        "The damaged copy is not a finished top-up product.");
            }
        }
        finally
        {
            Locale.currentLang = language; Recipes.recipes = recipes;
            Item.GlobalItems = items; ItemLootPool.pool = pool;
        }
    }

    private static void Verify(string directory)
    {
        object Open() => Activator.CreateInstance(Library, Members, null, [directory], null)!;
        var lib = Open();
        var catalog = new Catalog();
        Formula Recipe(string id, RecipeIngredient[] inputs, RecipeOutput[] outputs, string source = "pattern-test")
        {
            var formula = new Formula(id, "pattern-test", inputs, outputs, source: source);
            catalog.RegisterRecipe(formula);
            return formula;
        }
        bool Save(Formula formula, string product) => (bool)Call(lib, "TrySave", formula, product, null)!;
        bool Delete(string product) => (bool)Call(lib, "TryDelete", product, null)!;
        object[] route = [];
        object Plan(string product, int count = 1, Dictionary<string, int>? stock = null, Dictionary<string, int>? nearby = null)
        {
            object?[] args = [catalog, lib, product, count, stock, null, nearby];
            object plan = Planner.Invoke(null, args)!;
            route = ((IEnumerable)args[5]!).Cast<object>().ToArray();
            foreach (var step in Rows(plan, "Steps"))
                Check(ReferenceEquals(Prop<object>(route[Prop<int>(step, "EntryIndex")], "Recipe"), Prop<object>(step, "Recipe")),
                    "Every preview step must address its own exact execution recipe.");
            return plan;
        }

        var smelt = Recipe("smelt", [new("ore", 2)], [new("ingot", 3), new("sludge", 1, isLiquid: true)]);
        var alternative = Recipe("smelt", [], [new("ingot", 21)], source: "other-provider");
        var gear = Recipe("gear", [new("ingot", 2), new("tool", isCatalyst: true), new("tool", isCatalyst: true)], [new("gear", 2)]);
        Check(!Save(smelt, "item:sludge") && !Save(smelt, "") && !Save(smelt, "ingot"), "Encoding requires a typed, positive output of the selected recipe.");
        Check(Save(smelt, "liquid:sludge") && Save(alternative, "item:ingot") && Save(smelt, "item:ingot") && Save(gear, "item:gear"),
            "A second recipe replaces just the explicitly encoded output.");
        lib = Open();
        Check((bool)Call(lib, "Reload")! && Rows(lib, "Patterns").Length == 3, "All three outputs survive a new library instance.");
        var encoded = Call(lib, "Find", "ITEM:INGOT")!;
        Check(ReferenceEquals(Call(encoded, "Resolve", catalog), smelt), "Provider and recipe ID both participate in route identity.");

        object Materials(Formula recipe, string output) =>
            Activator.CreateInstance(PluginType("PatternMaterials"), Members, null, [catalog, lib, recipe, output], null)!;
        string Name(object row) => Prop<RecipeIngredient>(row, "Input").BrowseId;
        string Amount(object row) => Prop<string>(Prop<object>(row, "Count"), "FullText");
        var details = Materials(gear, "item:gear");
        Check(Rows(details, "Inputs").Select(r => (Name(r), Amount(r))).SequenceEqual([("item:ingot", "2"), ("item:tool", "1")]) &&
            Rows(details, "Raw").Select(r => (Name(r), Amount(r))).SequenceEqual([("item:ore", "2"), ("item:tool", "1")]),
            "The input grid and expanded tooltip totals are separate, including one shared tool and rounded smelting yield.");
        var liquid = Materials(smelt, "liquid:sludge");
        Check(Prop<int[]>(liquid, "OutputIndices").SequenceEqual([1, 0]) && Prop<double>(liquid, "Yield") == 1,
            "The encoded liquid goes first without losing the solid coproduct or the original recipe slot indices.");
        var many = Recipe("many-outputs", [], [.. Enumerable.Range(0, 15).Select(i => new RecipeOutput("part" + i)), new("part9", 2)]);
        var outputs = Materials(many, "item:part9");
        Check(Rows(outputs, "Inputs").Length == 0 && Prop<double>(outputs, "Yield") == 3 &&
            Prop<int[]>(outputs, "OutputIndices").SequenceEqual([9, 15, .. Enumerable.Range(0, 15).Where(i => i != 9)]),
            "Keep repeated target slots and the entire output tail beyond the first page, even with no materials.");
        var longRecipe = Recipe("many-inputs", [new("ore", 2), new("ore"), new("water", 200, isLiquid: true),
            new("water", 50, isLiquid: true), new("", .5f, qualityId: "fiber"), new("", .5f, qualityId: "fiber"),
            new("thread", minimumCondition: .75f), new("thread"), new("last")], [new("canvas")]);
        Check(Save(longRecipe, "item:canvas"), "Encode a pattern with more inputs than fit the old strip.");
        var direct = Rows(Materials(longRecipe, "item:canvas"), "Inputs");
        Check(direct.Select(Amount).SequenceEqual(["3", "250mL", "2", "1", "1", "1"]) && Name(direct[^1]) == "item:last",
            "All material totals include singles, liquid volume and repeated quality slots, keeping distinct condition gates.");

        var onHand = new Dictionary<string, int> { ["gear"] = 900, ["ingot"] = 2, ["tool"] = 1 };
        var plan = Plan("item:gear", 5, onHand, new() { ["item:ore"] = 1 });
        var steps = Rows(plan, "Steps");
        Check(steps.Select(s => Prop<object>(s, "Recipe")).SequenceEqual([smelt, gear]) &&
            steps.Select(s => Prop<int>(s, "Batches")).SequenceEqual([2, 3]), "An order is new output; round each remaining material demand to complete batches.");
        Expect(plan, "Results", "item:gear", 5); Expect(plan, "Surplus", "item:gear", 1);
        Expect(plan, "Surplus", "item:ingot", 2); Expect(plan, "Surplus", "liquid:sludge", 2);
        Expect(plan, "Missing", "item:ore", 3); Expect(plan, "Inputs", "item:tool", 1);
        VerifyOnlyShiftCancelPersistsShortages(catalog, lib, plan, directory);
        Check(onHand["ingot"] == 2 && Rows(plan, "Missing").Length == 1 && Rows(plan, "Links").Any(link =>
            Prop<int?>(link, "ProducerEntryIndex") == Prop<int>(steps[0], "EntryIndex") && Prop<int?>(link, "ConsumerEntryIndex") == Prop<int>(steps[1], "EntryIndex") &&
            Prop<string>(link, "ItemId") == "item:ingot" && Prop<double>(link, "Quantity") == 4), "Shares exact planned allocations, reuses tools, and keeps stock snapshots read-only.");
        Check(!Rows(Plan("item:gear", 1, new() { ["ingot"] = 2, ["tool"] = 1 }), "Missing").Any(), "Stock covers every input without crafting a dependency.");

        Check((bool)Call(lib, "TrySetManualOnly", "item:ingot", true, null)! && (bool)Call(lib, "Reload")!,
            "Manual-only restriction persists.");
        plan = Plan("item:gear", 5, onHand, new() { ["ore"] = 20 });
        Check(route.Length == 1 && Prop<Formula>(route[0], "Recipe") == gear && Rows(plan, "Diagnostics").Length == 0,
            "Do not expand a manual-only input, even with enough ore to smelt it.");
        Expect(plan, "ExternalShortages", "item:ingot", 4);
        Check(Rows(Plan("item:gear", 1, onHand), "Missing").Length == 0 && route.Length == 1,
            "Existing stock of a manual-only input can still fund a consumer.");
        Check(Rows(Plan("liquid:sludge"), "Steps").Length == 1 && !(bool)Call(lib, "RequiresManualCraft", "liquid:sludge", smelt, catalog)!,
            "A separately encoded coproduct of the same recipe is independent.");
        Check(Delete("item:ingot") && (bool)Call(lib, "Reload")!, "Deleting an encoded output persists.");
        plan = Plan("item:gear");
        Check(Rows(plan, "Steps").Length == 1, "Neither an unencoded catalog alternative nor encoding a coproduct enables a producer.");
        Expect(plan, "Missing", "item:ingot", 2);
        plan = Plan("item:ingot", 4, new() { ["ingot"] = 100 });
        Check(Rows(plan, "Steps").Length == 0 && Has(plan, "MissingRecipe"), "A fresh production request with no encoded route is incomplete.");
        Expect(plan, "Missing", "item:ingot", 4);
        var emptyBook = Activator.CreateInstance(PluginType("BookmarkBook"), nonPublic: true)!;
        var sync = PluginType("OrderShortageBookmarks").GetMethod("Sync", BindingFlags.NonPublic | BindingFlags.Static)!;
        Check(sync.Invoke(null, [emptyBook, "0", "item:ingot", 4, plan])!.ToString() == "Changed" &&
            ((IEnumerable)emptyBook.GetType().GetField("Entries", Members)!.GetValue(emptyBook)!).Cast<object>()
                .Select(entry => Prop<string>(entry, "Id")).SequenceEqual(["item:ingot"]),
            "An unavailable target recipe still bookmarks the target, but never invents the missing output as a material.");

        var tear = Recipe("tear", [new("roll")], [new("torn-bandage")]);
        var roll = Recipe("roll", [new("thread"), new("torn-bandage")], [new("roll"), new("scrap")]);
        Check(Save(tear, "item:torn-bandage") && Save(roll, "item:roll"), "Encode both directions of the conversion.");
        foreach (var stock in new Dictionary<string, int>[] { new(), new() { ["torn-bandage"] = 10, ["thread"] = 1 } })
        {
            plan = Plan("item:torn-bandage", 2, stock, new() { ["ITEM:TORN-BANDAGE"] = 5, ["roll"] = 1 });
            Check(Has(plan, "Cycle") && route.Length == 1 && Prop<Formula>(route.Single(), "Recipe") == tear &&
                Rows(plan, "Inputs").Length == 1 && Rows(plan, "Surplus").Length == 0 && Rows(plan, "Links").Length == 2,
                "Do not recycle carried or nearby bandages. Roll back the reverse conversion, its costs and its coproducts.");
            Expect(plan, "ExternalShortages", "item:roll", 1);
        }
        plan = Plan("item:torn-bandage", stock: new() { ["roll"] = 1 });
        Check(route.Length == 1 && !Rows(plan, "Missing").Any() && !Rows(plan, "Diagnostics").Any(),
            "Use a real roll directly without traversing the reverse recipe.");
        var sew = Recipe("sew", [new("strip")], [new("roll")]);
        var cut = Recipe("cut", [new("torn-bandage")], [new("strip")]);
        Check(Save(sew, "item:roll") && Save(cut, "item:strip"), "Encode a longer loop.");
        plan = Plan("item:torn-bandage", stock: new() { ["torn-bandage"] = 1 });
        Check(Has(plan, "Cycle") && route.Length == 1, "A third conversion cannot disguise a return to the order target.");
        Expect(plan, "Missing", "item:roll", 1);
        var self = Recipe("self", [new("self")], [new("self", 2)]);
        Check(Save(self, "item:self"), "Encode a self-consuming recipe.");
        plan = Plan("item:self", stock: new() { ["self"] = 1 });
        Check(Has(plan, "Cycle") && route.Length == 0 && !Rows(plan, "Links").Any() && !Rows(plan, "Surplus").Any(),
            "Even a positive yield must not enable a self-consuming order.");

        var b = Recipe("from-ore", [new("ore")], [new("B"), new("A")]);
        var ab = Recipe("assemble-ab", [new("A"), new("B")], [new("AB")]);
        Check(Save(b, "item:B") && Save(ab, "item:AB"), "Encode a coproduct producer and a consumer with reversed ingredient order.");
        plan = Plan("item:AB", stock: new() { ["ore"] = 1 });
        Check(!Rows(plan, "Missing").Any() && Rows(plan, "Surplus").Length == 0, "A later producer can cover an earlier leaf with an actual coproduct.");
        var locked = Recipe("needs-seed", [new("seed")], [new("sprout"), new("seed")]);
        Check(Save(locked, "item:sprout"), "Encode a seed-returning recipe.");
        Expect(Plan("item:sprout"), "Missing", "item:seed", 1);

        var tool = Recipe("rough-tool", [], [new("hammer", condition: .4f)]);
        var hammering = Recipe("hammering", [new("hammer", isCatalyst: true), new("hammer", isCatalyst: true, minimumCondition: .9f)], [new("panel")]);
        Check(Save(tool, "item:hammer") && Save(hammering, "item:panel"), "Encode a low-condition tool and its uses.");
        plan = Plan("item:panel");
        Expect(plan, "Missing", "item:hammer", 1);
        Check(Prop<RecipeIngredient>(Rows(plan, "Missing").Single(), "Ingredient").MinimumCondition == .9f,
            "The supplied rough tool must not hide a stricter unsatisfied retained-tool slot.");

        catalog.RegisterItem(new CatalogItem("fiber", tags: ["order-weave"]));
        var weave = Recipe("weave", [new("", 2, requiredTag: "order-weave")], [new("cloth")]);
        Check(Save(weave, "item:cloth"), "Encode a generic-input pattern.");
        plan = Plan("item:cloth", stock: new() { ["fiber"] = 2 });
        Check(!Rows(plan, "Missing").Any() && Prop<IReadOnlyDictionary<int, string>>(route.Single(), "PreferredIngredients")[0] == "item:fiber",
            "The route pins exactly the material shown in the preview.");
        Check(Has(Plan("item:cloth"), "RequirementUnresolved"), "No usable generic candidate is diagnosed.");
        catalog.RegisterItem(new CatalogItem("flax", tags: ["order-weave"]));
        plan = Plan("item:cloth", 3, new() { ["fiber"] = 4 }, new() { ["flax"] = 2 });
        Check(Rows(plan, "Missing").Length == 0 && Rows(plan, "Diagnostics").Length == 0 &&
            route.Select(r => Prop<IReadOnlyDictionary<int, string>>(r, "PreferredIngredients")[0]).SequenceEqual(["item:fiber", "item:flax"]) &&
            Rows(plan, "Steps").Select(s => Prop<int>(s, "Batches")).SequenceEqual([2, 1]),
            "Without favorites, cover three batches with two compatible stockpiles and keep each route pin executable.");
        Check(Rows(Plan("item:cloth", 3, new() { ["fiber"] = 4, ["flax"] = 1 }), "Missing").Length != 0,
            "A short pile cannot supply a whole extra batch.");

        var strand = new RecipeIngredient("", requiredTag: "order-weave", displayName: "Strand");
        var rope = Recipe("test-rope", [strand, strand], [new("test-rope")]);
        Check(Save(rope, "item:test-rope"), "Encode a two-slot rope pattern.");
        var shortage = Plan("item:test-rope");
        var config = new BepInEx.Configuration.ConfigFile(Path.Combine(directory, "rope.cfg"), false) { SaveOnConfigSet = false };
        var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(PluginType("Plugin"));
        plugin.GetType().GetField("_language", Members)!.SetValue(plugin, config.Bind("NotEnoughItems", "Language", "en"));
        var window = Activator.CreateInstance(PluginType("NeiWindow"), Members, null, [plugin, config, directory], null)!;
        window.GetType().GetField("_catalog", Members)!.SetValue(window, catalog);
        var state = window.GetType().GetField("_orderPreview", Members)!.GetValue(window)!;
        (string Message, string Details)[] Issues() => ((string, string)[])state.GetType().GetField("Issues", Members)!.GetValue(state)!;
        Call(window, "PreparePlanPreview", state, shortage, null);
        Check(Rows(shortage, "Diagnostics").Length == 2 && Issues().Single().Message.Contains("Strand") && Issues()[0].Message.Contains('2'),
            "The order page summarizes both missing strands without losing the per-slot execution blockers.");
        var funded = Plan("item:test-rope", 1, new() { ["flax"] = 1 }, new() { ["fiber"] = 1 });
        Call(window, "PreparePlanPreview", state, funded, null);
        Check(Issues().Length == 0 && Rows(funded, "Missing").Length == 0 &&
            Prop<IReadOnlyDictionary<int, string>>(route.Single(), "PreferredIngredients").Count == 2,
            "Carried and nearby samples satisfy both rope pins and remove stale warnings.");

        Recipe("gear", [new("new-raw")], [new("gear", 20)]);
        plan = Plan("item:gear");
        Check(Has(plan, "MissingRecipe") && !Rows(plan, "Steps").Any(), "A provider changing the same recipe ID requires re-encoding.");
        string active = Path.Combine(directory, "patterns.json");
        var document = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(active));
        ((Newtonsoft.Json.Linq.JArray)document["patterns"]!).Add("broken-record");
        File.WriteAllText(active, document.ToString());
        lib = Open();
        Check(!(bool)Call(lib, "Reload")! && Rows(lib, "Issues").Length == 1 && Call(lib, "Find", "item:cloth") != null,
            "A corrupt record is reported while unrelated valid patterns still load.");
        Check(!Rows(Plan("item:cloth", stock: new() { ["fiber"] = 2 }), "Missing").Any(), "Healthy patterns remain usable after a partial reload.");
    }

    // Use actual allocation results and the built window's bookmark file. No GUI event,
    // network request or native crafting action is needed to exercise these transitions.
    private static void VerifyOnlyShiftCancelPersistsShortages(Catalog catalog, object patterns, object oldSnapshot, string directory)
    {
        BepInEx.Configuration.ConfigFile OpenConfig() => new(Path.Combine(directory, "shortage.cfg"), saveOnInit: false) { SaveOnConfigSet = false };
        Type type = PluginType("NeiWindow");
        object Window() => Activator.CreateInstance(type, Members, null, [null, OpenConfig(), directory], null)!;
        var window = Window();
        FieldInfo Field(string name) => type.GetField(name, Members)!;
        object? Get(string name) => Field(name).GetValue(window);
        object[] Entries() => ((IEnumerable)Get("_book")!.GetType().GetField("Entries", Members)!.GetValue(Get("_book"))!).Cast<object>().ToArray();
        int Version() => (int)Get("_productionContext")!;
        int version = 0;
        bool Exited() => !Prop<bool>(window, "ModalOpen") && !Prop<bool>(window, "OrderMode") && Get("_orderPage")!.ToString() == "Library";
        bool AtTerminal() => Prop<bool>(window, "OrderTerminalVisible") && Prop<bool>(window, "OrderTerminalAtHome") &&
            Get("_orderProduct") == null && Get("_orderPlan") == null && Get("_orderAmount") is "1" && Get("_orderQuantity") is 0;
        void OpenTerminalOrder() => Call(window, "OpenOrderAmount", "item:gear", "library", Type.Missing);
        string? Cancel(bool shift, int quantity = 5) => Call(window, "CancelOrderPlan", "item:gear", quantity, shift)?.ToString();
        void Preview(int quantity = 5)
        {
            Check(Get("_orderPage")!.ToString() == "Amount" && Get("_orderProduct") is "item:gear", "Start with an open quantity editor.");
            version = Version();
            Field("_orderAmount").SetValue(window, quantity.ToString());
            Call(window, "RefreshOrderPlan", "item:gear", quantity);
            Call(window, "ShowOrderReview", "item:gear", quantity);
        }

        Field("_catalog").SetValue(window, catalog);
        Field("_orderPatterns").SetValue(window, patterns);
        Call(window, "OpenMiddleOrder", "item:gear");
        Field("_patternSearch").SetValue(window, "gear");
        var descending = (BepInEx.Configuration.ConfigEntry<bool>)Get("_patternDescending")!;
        descending.Value = true;
        Preview();
        Check(Rows(Get("_orderPlan")!, "Missing").Length > 0 && Entries().Length == 0 && Version() == version,
            "Opening an incomplete plan (or recalculating it for confirmation) cannot create a shortage bookmark.");
        Check((bool)Call(window, "BackOrderTerminal")! && Get("_orderPage")!.ToString() == "Amount" && Version() == version, "Back is read-only.");
        Preview();
        Check(Call(window, "CloseCurrentLayer")!.ToString() == "BackOrder" && Get("_orderPage")!.ToString() == "Amount" && Version() == version,
            "The global close action behaves as Back, not as Shift+Cancel.");
        Preview();
        Check(Cancel(false) == null && Exited() && Get("_orderProduct") == null &&
            Get("_orderPlan") == null && (string?)Get("_orderAmount") == "1" && (string?)Get("_patternSearch") == "gear" &&
            descending.Value && !(bool)Get("_producing")! && Entries().Length == 0 && Version() == version + 1,
            "Cancelling a standalone middle order exits and never saves or starts the order.");
        Call(window, "ExitOrderMode", "start");
        Check(Exited() && Version() == version + 1, "A native handoff must not reopen an already closed terminal.");
        Call(window, "ToggleOrderMode");
        Check(Prop<bool>(window, "OrderTerminalVisible") && Prop<bool>(window, "OrderTerminalAtHome") &&
            Get("_orderPlan") == null && (string?)Get("_patternSearch") == "gear" && descending.Value,
            "Reopening after cancellation shows the pattern library with the saved filter and no stale plan.");

        Field("_patternScrollRow").SetValue(window, 2);
        OpenTerminalOrder();
        Preview();
        Check(Cancel(false) == null && AtTerminal() && Get("_patternSearch") is "gear" && descending.Value &&
            Get("_patternScrollRow") is 2 && ReferenceEquals(Get("_orderPatterns"), patterns) && Entries().Length == 0,
            "A terminal Cancel returns to the same filtered rack without saving or retaining the plan.");
        Call(window, "OpenOrderAmount", "item:gear", Type.Missing, Type.Missing);
        Preview();
        Check(Get("_returnToOrderTerminal") is true, "The terminal catalog has the same return destination.");
        Call(window, "ExitOrderMode", "start");
        Field("_producing").SetValue(window, true);
        Call(window, "RestoreOrderTerminal");
        Check(Exited(), "The modal must stay closed while the native job owns the surface.");
        Field("_producing").SetValue(window, false);
        Call(window, "RestoreOrderTerminal");
        Check(AtTerminal() && Get("_patternSearch") is "gear" && descending.Value && Get("_patternScrollRow") is 2 &&
            ReferenceEquals(Get("_orderPatterns"), patterns), "Completion restores the library and its filter, not the old plan.");
        OpenTerminalOrder();
        Call(window, "RestoreOrderTerminal");
        Check(Get("_orderPage")!.ToString() == "Amount", "A stale completion must not replace a new order.");
        Call(window, "BackOrderTerminal");
        Call(window, "OpenMiddleOrder", "item:gear");
        Preview();
        Field("_orderPlan").SetValue(window, oldSnapshot); // Preview said 3 ore, and the tool was covered.
        Check(Cancel(true) == "Changed" && AtTerminal() && !(bool)Get("_producing")!,
            "A middle order from the open rack returns there after an explicit shortage save without crafting.");
        var saved = Entries();
        Check(saved.Select(e => (Prop<string>(e, "Id"), (int)e.GetType().GetField("Quantity", Members)!.GetValue(e)!))
            .SequenceEqual([("item:gear", 5), ("item:ore", 4), ("item:tool", 1)]),
            "Shift-click Add bookmark must recalculate from current (empty) stock, saving the target first and then four ore and one shared tool.");
        Check((bool)Call(Get("_book")!, "IsCollapsed", Get("_group"), Prop<string>(saved[0], "Group"))!,
            "Shift-click Add bookmark creates a collapsed group for the target and its materials.");
        OpenTerminalOrder();
        Preview();
        Check(Entries().SequenceEqual(saved) && Version() == version && Cancel(false) == null && AtTerminal() && Version() == version + 1,
            "Viewing or discarding a plan must not refresh a saved shortage list.");
        OpenTerminalOrder();
        Preview();
        Check(Cancel(true) == "Unchanged" && AtTerminal() && Version() == version + 1, "Saving the same snapshot twice must not duplicate or rewrite it.");

        var book = Get("_book")!;
        for (int i = saved.Length; i < 2048; ++i)
            Check(Call(book, "Add", Get("_group"), "item:manual", 1, "", true, null, false) != null, "Fill the remaining space.");
        Call(window, "ToggleOrderMode");
        Call(window, "OpenMiddleOrder", "item:gear");
        Preview(6);
        Check(Cancel(true, 6) == "Changed" && Exited() && Version() == version + 2,
            "Changing the quantity updates the existing target group even when the book has no free slots.");
        Call(window, "ToggleOrderMode");
        OpenTerminalOrder();
        Preview();
        var beforeFull = Call(book, "Serialize", new object?[] { null });
        Check(Call(window, "CancelOrderPlan", "item:new-target", 1, true)?.ToString() == "NoCapacity" &&
            Prop<bool>(window, "OrderTerminalVisible") && (bool)Get("_shortageBookFull")! && Get("_orderPage")!.ToString() == "Plan" && Version() == version &&
            Equals(Call(book, "Serialize", new object?[] { null }), beforeFull),
            "A new target group cannot be added to a full book; the plan stays open with a capacity warning.");
        Check(Cancel(false, 6) == null && AtTerminal() && Version() == version + 1, "A failed save retains the terminal return destination.");
        OpenTerminalOrder();
        Field("_catalog").SetValue(window, new Catalog()); // Simulate an unavailable recipe; the missing root isn't a shopping item.
        Preview(6);
        Check(Cancel(true, 6) == "Unchanged" && AtTerminal() && Version() == version + 1 &&
            Equals(Call(book, "Serialize", new object?[] { null }), beforeFull), "Without an identifiable shortage, keep the existing target group untouched.");
        window = Window();
        Check(Entries().Length == 2048, "The last successful save, including merged target updates, reloads from the bookmark file.");
    }

    private static Type PluginType(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static object? Call(object instance, string name, params object?[] args) => instance.GetType().GetMethod(name, Members)!.Invoke(instance, args);
    private static T Prop<T>(object instance, string name) => (T)instance.GetType().GetProperty(name, Members)!.GetValue(instance)!;
    private static object[] Rows(object instance, string name) => Prop<IEnumerable>(instance, name).Cast<object>().ToArray();
    private static bool Has(object plan, string code) => Rows(plan, "Diagnostics").Any(d => Prop<object>(d, "Code").ToString() == code);
    private static void Expect(object plan, string group, string id, double units) => Check(Rows(plan, group).Any(a =>
        Prop<string>(a, "ItemId") == id && Prop<double>(a, "Quantity") == units), $"Expected {units} units of {id} in {group}.");
    private static void Check(bool pass, string description) { if (!pass) throw new InvalidOperationException(description); }
}
