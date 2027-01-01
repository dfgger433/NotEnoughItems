using System.Reflection;
using NotEnoughItems;
using UnityEngine;
using Category = NotEnoughItems.RecipeCategory;
using Row = NotEnoughItems.Recipe;

internal static class RecipeMethodsTests
{
    internal static void AlternateRows()
    {
        // Two providers can use the same local recipe ID. Both alternatives belong in the result.
        var cast = new Row("gear", "metal", [new RecipeIngredient("ingot")], [new RecipeOutput("gear")], source: "a");
        var cut = new Row("gear", "METAL", [new RecipeIngredient("plate")], [new RecipeOutput("gear")], source: "b");
        var toolUse = new Row("hold", "metal", [new RecipeIngredient("ingot", isCatalyst: true)], [new RecipeOutput("die")]);
        var press = new Row("press", "press", [new RecipeIngredient("ingot")], [new RecipeOutput("gear")]);
        Category[] categories = [new("press", "Press"), new("metal", "Metalwork"), new("unused")];

        // These are the already-matched production and reverse-use index rows, not the whole catalog.
        var producesGear = RecipeMethods.Group([cut, press, cast], categories, chinese: true);
        var usesIngot = RecipeMethods.Group([press, cast, toolUse], categories, chinese: true);

        Check(producesGear.Select(m => m.Name).SequenceEqual(["Metalwork", "Press"]) &&
            producesGear[0].Recipes.SequenceEqual([cut, cast]) && producesGear[1].Recipes.SequenceEqual([press]),
            "Keep both recipes for one output, in index order, without adding an All or unused method.");
        Check(usesIngot.Select(m => m.Name).SequenceEqual(["Press", "Metalwork"]) &&
            usesIngot[0].Recipes.SequenceEqual([press]) && usesIngot[1].Recipes.SequenceEqual([cast, toolUse]),
            "A usage starts with its own first method and retains both material and tool uses.");

        var withContents = RecipeMethods.ForLookup(usesIngot, usage: true, hasContainer: true, chinese: true);
        Check(withContents.Length == usesIngot.Length + 1 && withContents.Take(usesIngot.Length).SequenceEqual(usesIngot) &&
            withContents[^1] is { Id: RecipeMethods.ContainerId, Name: "容器内容", Recipes.Count: 0 } &&
            RecipeMethods.ForLookup(producesGear, false, true, false) == producesGear &&
            RecipeMethods.ForLookup(usesIngot, true, false, false) == usesIngot &&
            RecipeMethods.ForLookup(producesGear, false, false, false) == producesGear,
            "Only usage lookups of containers append a non-craftable contents tab, preserving the ordinary methods.");
        Check(withContents[^1] is { TabIconItemId: "gravbag", MachineId: "" },
            "Use the gravity bag icon for container contents without adding a recipe catalyst.");

        MaterialUsesFirst();
    }

    private static void MaterialUsesFirst()
    {
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("part", tags: ["metal"], qualities: [new CraftingQuality("cut", 1f)]));
        catalog.RegisterItem(new CatalogItem("part", kind: CatalogItemKind.Liquid));
        var tool = new RecipeIngredient("part", isCatalyst: true);
        var material = new RecipeIngredient("PART");
        var liquid = new RecipeIngredient("part", isLiquid: true);
        var quality = new RecipeIngredient("", amount: 2f, qualityId: "cut");
        Row Bench(string id, params RecipeIngredient[] inputs) => new(id, "bench", inputs, [new RecipeOutput("result")]);
        // Provider rows enter the index in ID order, deliberately interleaving both roles.
        var machine = new Row("1.machine", "press", [], [], machineId: "part");
        var held = Bench("2.held", tool, new RecipeIngredient("other"));
        var mixed = Bench("3.mixed", quality, tool, material);
        var generic = Bench("4.generic", quality, new RecipeIngredient("part", ignoredItemId: "part"));
        var fluid = Bench("5.fluid", tool, liquid);
        var exact = Bench("6.exact", material, new RecipeIngredient("other", isCatalyst: true));
        var tag = Bench("7.tag", new RecipeIngredient("", requiredTag: "metal"));
        catalog.ReplaceSource("test", [], [machine, held, mixed, generic, fluid, exact, tag]);

        // Exercise the built inspector, including its merge of a vessel's uses with its liquid's uses.
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var window = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        void Set(string name, object value) => type.GetField(name, flags)!.SetValue(window, value);
        var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type.GetField("_plugin", flags)!.FieldType);
        var config = new BepInEx.Configuration.ConfigFile(Path.Combine(Path.GetTempPath(), $"nei-usage-{Guid.NewGuid():N}.cfg"),
            saveOnInit: false) { SaveOnConfigSet = false };
        plugin.GetType().GetField("_language", flags)!.SetValue(plugin, config.Bind("test", "language", "en"));
        Set("_plugin", plugin);
        Set("_catalog", catalog);
        Row[][] Lookup(string id, bool usage, params string[] contents)
        {
            Set("_item", id);
            Set("_usage", usage);
            Set("_lookupContents", contents);
            Set("_methodRevision", -1);
            var methods = (Array)type.GetMethod("GetRecipeMethods", flags)!.Invoke(window, null)!;
            return methods.Cast<object>().Select(m => ((IEnumerable<Row>)m.GetType().GetProperty("Recipes", flags)!.GetValue(m)!).ToArray()).ToArray();
        }

        var uses = Lookup("item:part", true);
        Check(uses.Length == 2 && uses[0].SequenceEqual([mixed, exact, held, generic, fluid, tag]) && uses[1].SequenceEqual([machine]),
            "Show the material tab first and keep both groups stable, including weak qualities, tags and same-ID liquids.");
        Row[] combined = [mixed, fluid, exact, held, generic, tag];
        Check(Lookup("item:part", true, "liquid:part")[0].SequenceEqual(combined) &&
            Lookup("part", true)[0].SequenceEqual(combined),
            "A filled vessel or ambiguous raw ID includes the liquid's direct uses. Show each recipe only once.");
        Check(Lookup("item:result", false).Single().SequenceEqual([held, mixed, generic, fluid, exact, tag]) &&
            catalog.GetRecipesUsing("item:part").SequenceEqual([machine, held, mixed, generic, fluid, exact, tag]),
            "Production lookups and the public usage index keep their original order.");
    }

    internal static void ContainerGridScrolls()
    {
        var area = new Rect(10, 20, 125, 65);
        var empty = new ContainerGrid(area, 30, 0);
        var partial = new ContainerGrid(area, 30, 3);
        var full = new ContainerGrid(area, 30, 8);
        Check(!empty.Scrollbar.Enabled && !partial.Scrollbar.Enabled && !full.Scrollbar.Enabled &&
            empty.VisibleCells(0) == (0, 8) && partial.VisibleCells(0) == (0, 8) && full.VisibleCells(0) == (0, 8),
            "An empty, partial or exactly full container keeps all frames without a scrollbar.");
        for (int i = 0; i < 8; i++)
        {
            var expected = new Rect(2.5f + i % 4 * 30, 2.5f + i / 4 * 30, 30, 30);
            Check(empty.Clip == area && empty.Cell(i, 0) == expected && partial.Cell(i, 0) == expected && full.Cell(i, 0) == expected,
                "Unused cells keep the same centered positions as occupied cells.");
        }

        var overflow = new ContainerGrid(area, 30, 9);
        Check(overflow.Scrollbar.Enabled && overflow.Clip.xMax <= overflow.Scrollbar.Hit.xMin &&
            overflow.Scrollbar.MaxScroll == 25 && overflow.Cell(8, 25).yMax == area.height,
            "One extra slot reserves the lane, reflows into three columns and stays fully reachable.");

        var grid = new ContainerGrid(area, 30, 10000);
        var bar = grid.Scrollbar;
        float next = bar.Wheel(0, 3, 30);
        Check(next == 30 && grid.VisibleCells(0) == (0, 9) && grid.VisibleCells(next) == (3, 12) &&
            grid.Cell(3, next) == grid.Cell(0, 0), "The wheel advances one row, keeping overlapping rows visible.");
        Check(grid.VisibleCells(27) == (0, 12) && grid.Cell(0, 27).yMin == -27 && grid.Cell(9, 27).yMax > area.height,
            "A partial drag includes both clipped edge rows, not the entire container.");
        float last = bar.MaxScroll;
        Check(bar.Wheel(0, -1, 30) == 0 && bar.Wheel(last, 1, 30) == last && bar.Wheel(last, -1, 30) == last - 30 &&
            grid.VisibleCells(last) == (9993, 10002) && grid.Cell(9999, last).yMax == area.height,
            "Stop at either end without wrapping, keeping the final item and two blank frames aligned.");
    }

    internal static void MethodNavigationIsIndependentOfRecipePages()
    {
        var assembled = new Row("assemble", "bench", [], [new RecipeOutput("gear")]);
        var repaired = new Row("repair", "bench", [], [new RecipeOutput("gear")]);
        var pressed = new Row("press", "press", [], [new RecipeOutput("gear")]);
        Category[] categories = [new("bench", "Workbench"), new("press", "Press")];
        var methods = RecipeMethods.Group([assembled, repaired], categories, chinese: false);
        var pages = new RecipePages();
        pages.Build(methods.Single().Recipes, _ => 100f, 100f);

        Check(!RecipeMethods.CanSwitch(0) && !RecipeMethods.CanSwitch(methods.Length) &&
            RecipeMethods.Cycle(0, -1, methods.Length) == 0 && methods[0].Name == "Workbench" && pages.Count == 2,
            "A single method keeps its name and cannot switch, even when its recipe pages can turn.");

        methods = RecipeMethods.Group([assembled, pressed], categories, chinese: false);
        int next = RecipeMethods.Cycle(0, 1, methods.Length);
        pages.Build(methods[next].Recipes, _ => 100f, 100f);

        Check(RecipeMethods.CanSwitch(methods.Length) && methods[next].Name == "Press" &&
            methods[next].Recipes.Single() == pressed && pages.Count == 1 && RecipeMethods.Cycle(next, 1, methods.Length) == 0,
            "Switching methods updates their name and rows even when there is only one recipe page.");
    }

    internal static void DebugPreviewNavigatesOnePageAtATime()
    {
        var window = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiWindow", throwOnError: true)!;
        var toggle = window.GetField("_previewMethodTabs", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Check(!(bool)toggle.GetValue(System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(window))!,
            "The preview is disabled by default and is not loaded from config.");

        foreach (int width in new[] { 104, 140, 180, 228 })
        {
            var panel = new RecipePanelLayout(new UnityEngine.Rect(0, 0, width, 400));
            int capacity = panel.TabsPerPage;
            var methods = RecipeMethods.PreviewTabs(capacity, chinese: true);
            var english = RecipeMethods.PreviewTabs(capacity, chinese: false);
            int pageCount = panel.TabPageCount(methods.Length);
            Check(methods.Length == capacity * 2 && pageCount == 2 &&
                methods.All(method => method.Recipes.Count == 0 && method.MachineId.Length == 0),
                "Provide exactly two pages of preview tabs without exposing fake recipe or machine actions.");
            Check(methods.Select(method => method.TabLabel).Distinct().Count() == methods.Length &&
                methods.Select(method => method.Id).SequenceEqual(english.Select(method => method.Id)) &&
                methods[0].Name == "测试方式 01" && english[0].Name == "Test method 01",
                "Every preview tab is distinguishable without changing the selection key when changing language.");
            Check(panel.TabPageStart(0) == 0 && panel.TabPageEnd(0, methods.Length) == capacity &&
                panel.TabPageStart(1) == capacity && panel.TabPageEnd(1, methods.Length) == methods.Length &&
                RecipeMethods.Cycle(0, 1, methods.Length) == 1 && RecipeMethods.Cycle(0, -1, methods.Length) == methods.Length - 1,
                "Tab arrows change the visible page, while method arrows remain a distinct one-method selection.");
            for (int page = 0; page < pageCount; page++)
            {
                int start = panel.TabPageStart(page);
                float edge = panel.TabArea.xMin;
                for (int i = start; i < panel.TabPageEnd(page, methods.Length); i++)
                {
                    Rect tab = panel.Tab(i - start);
                    Check(methods[i].TabLabel == FormattableString.Invariant($"{i + 1:00}") &&
                        Math.Abs(tab.xMin - edge) < .001f && tab.xMax <= panel.TabArea.xMax + .001f,
                        "Each preview page fills its slots from the left edge, in order starting with 01 on page one.");
                    edge = tab.xMax;
                }
            }
            var pager = new RecipeMethodTabPager();
            int selected = RecipeMethods.SelectedIndex(methods, id: null);
            pager.Show(panel, methods, selected);
            var (left, right) = panel.TabArrows();
            var next = right.center;
            var previous = left.center;
            Check(!pager.TurnOnPress(panel, methods.Length, EventType.MouseDown, 1, next) &&
                !pager.TurnOnPress(panel, methods.Length, EventType.MouseDown, 0, panel.NextMethod.center) &&
                !pager.TurnOnPress(panel, methods.Length, EventType.MouseDown, 0, new Vector2(next.x, right.yMax)) &&
                pager.Page == 0, "Right-click, the lower method arrow and the panel seam are not tab-page hits.");
            Check(pager.TurnOnPress(panel, methods.Length, EventType.MouseDown, 0, next) && pager.Page == 1,
                "Next must display the next page immediately, even when no MouseUp reaches the inspector.");
            Check(!pager.TurnOnPress(panel, methods.Length, EventType.MouseUp, 0, next) &&
                !pager.TurnOnPress(panel, methods.Length, EventType.Repaint, 0, next), "Release and repaint do not turn the page again.");
            pager.Show(panel, methods, selected);
            pager.Show(panel, english, selected); // A language change preserves the browsing position.
            Check(pager.Page == 1 && panel.TabPageStart(pager.Page) == capacity && selected == 0,
                "Next holds the second page across redraws without switching the current method.");
            Check(pager.TurnOnPress(panel, methods.Length, EventType.MouseDown, 0, previous), "Previous accepts a left press.");
            pager.Show(panel, methods, selected);
            Check(pager.Page == 0, "Previous holds the first page on redraw.");
            Check(pager.TurnOnPress(panel, methods.Length, EventType.MouseDown, 0, previous) && pager.Page == 1,
                "Previous wraps from the first page to the last.");
            Check(pager.TurnOnPress(panel, methods.Length, EventType.MouseDown, 0, next) && pager.Page == 0,
                "Next wraps from the last page to the first.");
            pager.TurnOnPress(panel, methods.Length, EventType.MouseDown, 0, next);
            int revealed = capacity > 1 ? RecipeMethods.Cycle(selected, 1, methods.Length) : selected;
            pager.Show(panel, methods, revealed, reveal: true);
            Check(pager.Page == 0, "Changing the method with the lower arrow reveals its tab.");
            pager.Show(panel, methods, capacity);
            Check(pager.Page == 1, "Selecting an off-page method reveals its page.");
            pager.Show(panel, [methods[0]], 0);
            Check(pager.Page == 0 && panel.TabPageCount(1) == 1, "A shrinking result set cannot leave an empty page visible.");
            Check(!pager.TurnOnPress(panel, methodCount: 1, EventType.MouseDown, 0, next) && pager.Page == 0,
                "A single page cannot turn or consume the press.");
            pager.Show(panel, [], 0);
            Check(pager.Page == 0, "An empty lookup resets tab paging.");

            var partialThirdPage = methods.Append(new RecipeMethod("third", "Third page", [], string.Empty, null)).ToArray();
            pager.Show(panel, partialThirdPage, selected);
            Check(pager.TurnOnPress(panel, partialThirdPage.Length, EventType.MouseDown, 0, previous) && pager.Page == 2 &&
                panel.TabPageEnd(pager.Page, partialThirdPage.Length) - panel.TabPageStart(pager.Page) == 1,
                "Previous from the first page wraps backward to a partial third page, not forward to the second.");
            var close = panel.Close;
            Vector2 tabPointer = panel.Tab(0).center;
            Vector2 lastSlot = panel.Tab(capacity - 1).center;
            Check(!pager.TurnOnPress(panel, partialThirdPage.Length, EventType.MouseDown, 0, tabPointer) &&
                !pager.TurnOnPress(panel, partialThirdPage.Length, EventType.MouseDown, 0, lastSlot) &&
                !pager.TurnOnPress(panel, partialThirdPage.Length, EventType.MouseDown, 0, close.center) && pager.Page == 2,
                "Filled or empty slots and Close must not act as paging arrows on a short page.");
            Check(pager.TurnOnPress(panel, partialThirdPage.Length, EventType.MouseDown, 0, previous) && pager.Page == 1,
                "The left arrow stays at its full-page position and can turn back from the partial page.");
            Check(pager.TurnOnPress(panel, partialThirdPage.Length, EventType.MouseDown, 0, next) && pager.Page == 2 &&
                pager.TurnOnPress(panel, partialThirdPage.Length, EventType.MouseDown, 0, next) && pager.Page == 0,
                "Successive presses at the same right-arrow position advance and wrap past the partial page.");
            Check(!pager.TurnOnWheel(panel, methodCount: 1, tabPointer, 1f) &&
                !pager.TurnOnWheel(panel, partialThirdPage.Length, tabPointer, 0f) && pager.Page == 0,
                "A single tab page or a horizontal wheel event must not turn the rail.");
            Check(pager.TurnOnWheel(panel, partialThirdPage.Length, tabPointer, -3f) && pager.Page == 2,
                "One upward wheel event over the tabs wraps to the last page.");
            pager.Show(panel, partialThirdPage, selected);
            Check(pager.Page == 2, "Wheel paging preserves the selected method across redraws.");
            Check(!pager.TurnOnWheel(panel, partialThirdPage.Length, close.center, 1f) &&
                !pager.TurnOnWheel(panel, partialThirdPage.Length, panel.Method.center, 1f) &&
                !pager.TurnOnWheel(panel, partialThirdPage.Length, panel.Pages.center, 1f) && pager.Page == 2,
                "The partial-page Close button and the two lower rows stay outside the tab wheel area.");
            Check(pager.TurnOnWheel(panel, partialThirdPage.Length, lastSlot, 3f) && pager.Page == 0,
                "The last slot, even when empty, stays in the tab wheel area and wraps to the first page.");
        }
    }

    internal static void NativeAndMachineMethods()
    {
        var tools = NativeRow("hammer", "Tools");
        var food = NativeRow("ration", "Food");
        var cooker = new Row(RecipeMethods.CookingRecipeId, "native.cooking", [], [new RecipeOutput("steak")], machineId: "heater.cooker", source: "native");
        var inherited = new Row("press", "Tools", [], []);
        var explicitDefault = new Row("press-two", "tools", [], [], machineId: "PRESS");
        var mill = new Row("grind", "tools", [], [], machineId: "mill");
        Category[] categories = [new("Tools", "Tool bench", "press"), new("native.cooking", "Cooking", "heater.cooker"), new("Food")];
        Row[] rows = [tools, cooker, mill, food, inherited, explicitDefault];

        var methods = RecipeMethods.Group(rows, categories, chinese: true);

        Check(methods.Select(m => m.Name).SequenceEqual(["制作栏", "烹饪", "Tool bench · mill", "Tool bench"]),
            "Native categories share one crafting panel, but cooking and provider machines are actual, distinct methods.");
        Check(methods[0].Recipes.SequenceEqual([tools, food]) && methods[1].Recipes.SequenceEqual([cooker]) &&
            methods[2].Recipes.SequenceEqual([mill]) && methods[3].Recipes.SequenceEqual([inherited, explicitDefault]),
            "Do not absorb the native-source heater or provider rows sharing a native category. Inherit category machines case-insensitively.");
        var localized = RecipeMethods.Group(rows, categories, chinese: false);
        Check(localized[0].Name == "Crafting" && localized[1].Name == "Cooking" &&
            localized.Select(m => m.Id).SequenceEqual(methods.Select(m => m.Id)) &&
            methods.Select(m => m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == methods.Length,
            "Every selection needs a distinct ID; changing the display language must not reset it.");
        int first = RecipeMethods.SelectedIndex(methods, "retired-method");
        int next = RecipeMethods.Cycle(first, 1, methods.Length);
        int last = RecipeMethods.Cycle(first, -1, methods.Length);
        Check(first == 0 && next == 1 && last == methods.Length - 1 && RecipeMethods.Cycle(last, 1, methods.Length) == 0 &&
            RecipeMethods.SelectedIndex(localized, methods[next].Id.ToUpperInvariant()) == next &&
            localized[next].Recipes.Single() == cooker && RecipeMethods.Cycle(0, 1, 1) == 0,
            "Previous/next wrap and a locale change preserves the selected method and recipe rows.");
        Check(methods.Select(method => method.MachineId).SequenceEqual(["", "heater.cooker", "mill", "press"]),
            "The tab icon and catalyst rail use the same method-local machine key.");
    }

    internal static void BuiltInCookingLocalization()
    {
        const string categoryId = "native.cooking";
        const string recipeId = "native.process.cook-meat";
        var pluginType = typeof(Catalog).Assembly.GetType("NotEnoughItems.Plugin", throwOnError: true)!;
        var instance = pluginType.GetProperty("Instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var prior = instance.GetValue(null);
        var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(pluginType);
        var config = new BepInEx.Configuration.ConfigFile(Path.Combine(Path.GetTempPath(), $"nei-cooker-{Guid.NewGuid():N}.cfg"),
            saveOnInit: false) { SaveOnConfigSet = false };
        var language = config.Bind("NotEnoughItems", "Language", "en");
        pluginType.GetField("_language", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(plugin, language);
        instance.SetValue(null, plugin);
        try
        {
            var catalog = new Catalog();
            catalog.RegisterItem(new CatalogItem("steak", "Game steak"));
            string? methodId = null;
            foreach (bool chinese in new[] { false, true, false })
            {
                language.Value = chinese ? "zh-CN" : "en";
                catalog.Refresh();
                var native = catalog.GetRecipesProducing("item:steak").Single(recipe => recipe.Id == recipeId);
                var method = RecipeMethods.Group([native], catalog.RecipeCategories, chinese).Single();
                methodId ??= method.Id;
                string material = chinese ? "带肉类标签的物品" : "Meat-tagged item";
                Check(method.Name == (chinese ? "烹饪" : "Cooking") && native.Name == "Game steak" && method.Id == methodId &&
                    native.CategoryId == categoryId && native.MachineId == "heater.cooker" && native.Inputs.Single().BrowseId == "tag:meat" &&
                    native.Inputs.Single().DisplayName == material && native.Description.Contains(chinese ? "耐久" : "condition"),
                    "Translate NEI's own cooker labels without changing the game-provided name, method key, or ingredient ID.");
                Check(catalog.TryGetItem("tag:meat", out var item) && item.DisplayName == material &&
                    item.Description.Contains(chinese ? "烹饪加热器" : "cooker"), "The virtual requirement tooltip uses the same language.");
            }
        }
        finally { instance.SetValue(null, prior); }
    }

    internal static void MissingMetadataAndEmptyMatches()
    {
        Category[] categories = [new("unused")];
        Check(RecipeMethods.Group([], categories, chinese: true).Length == 0, "Empty lookups have no methods, even with registered categories.");

        var first = new Row("a", "x:y", [], [], machineId: "z");
        var second = new Row("b", "x", [], [], machineId: "y:z");
        var third = new Row("c", "crafting", [], []);
        var methods = RecipeMethods.Group([first, second, third], categories, chinese: true);
        Check(methods.Select(m => m.Name).SequenceEqual(["z", "y:z", "crafting"]) &&
            methods.Select(m => m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 3 &&
            methods.SelectMany(m => m.Recipes).SequenceEqual([first, second, third]),
            "Unregistered processes fall back to machine or category IDs, including IDs with separators.");
    }

    // Exercise actual normalized native rows, but do not call the game's crafting/localization code
    // or change Recipes.recipes in the headless process. The live handle is unnecessary for grouping.
    private static Row NativeRow(string id, string category) => (Row)Activator.CreateInstance(typeof(Row),
        BindingFlags.Instance | BindingFlags.NonPublic, null,
        [id, category, Array.Empty<RecipeIngredient>(), new[] { new RecipeOutput(id) }, "", id, "", "native",
            null, -1, true, false, false, false, 0], null)!;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
