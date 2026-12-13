using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using NotEnoughItems;

internal static class RuleSortTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

    internal static void InstalledProvider()
    {
        var nei = typeof(CatalogItem).Assembly;
        var sortMode = nei.GetType("NotEnoughItems.CatalogSortMode", throwOnError: true)!;
        var adapterType = nei.GetType("NotEnoughItems.RuleSort", throwOnError: true)!;
        var connect = adapterType.GetMethod("Connect", Static, [typeof(Assembly)])!;
        if (!Enum.GetNames(sortMode).Contains("Rules") || connect.Invoke(null, [nei]) != null)
            throw new InvalidOperationException("Rules must be available for a compatible provider only.");

        string providerPath = Path.Combine(AppContext.BaseDirectory, "InventoryRuleSorter.dll");
        if (!File.Exists(providerPath)) return;
        var assembly = Assembly.LoadFrom(providerPath);
        var adapter = connect.Invoke(null, [assembly])
            ?? throw new InvalidOperationException("The installed Inventory Rule Sorter API did not match NEI's bridge.");
        var api = assembly.GetType("InventoryRuleSorter.InventorySortApi", throwOnError: true)!;
        var ruleKind = assembly.GetType("InventoryRuleSorter.RuleKind", throwOnError: true)!;
        var sortRule = assembly.GetType("InventoryRuleSorter.SortRule", throwOnError: true)!;
        var profileType = assembly.GetType("InventoryRuleSorter.SortProfile", throwOnError: true)!;
        var ruleConstructor = sortRule.GetConstructor([ruleKind, typeof(bool), typeof(IEnumerable<string>)])!;
        var profileConstructor = profileType.GetConstructor([typeof(IEnumerable<>).MakeGenericType(sortRule)])!;
        var setProfile = api.GetMethod("SetCurrentProfile")!;
        var getProfile = adapterType.GetProperty("CurrentProfile", Instance)!;
        var sort = adapterType.GetMethod("Sort", Instance)!;
        var original = getProfile.GetValue(adapter);

        object Rule(string kind, bool descending = false, params string[] values) =>
            ruleConstructor.Invoke([Enum.Parse(ruleKind, kind), descending, values]);

        object Profile(params object[] rules)
        {
            var typed = Array.CreateInstance(sortRule, rules.Length);
            Array.Copy(rules, typed, rules.Length);
            return profileConstructor.Invoke([typed]);
        }

        void Expect(CatalogItem[] items, object profile, params string[] expected)
        {
            setProfile.Invoke(null, [profile]);
            var active = getProfile.GetValue(adapter);
            if (!ReferenceEquals(active, profile))
                throw new InvalidOperationException("NEI must read the provider's current profile.");
            var sorted = (CatalogItem[])sort.Invoke(adapter, [items, active, null])!;
            ExpectIds(sorted, expected);
        }

        try
        {
            CatalogItem[] items =
            [
                new("food", "Same", categoryId: "food"),
                new("tool", "Tool", categoryId: "tool", source: "example.mod"),
                new("tag:hidden", kind: CatalogItemKind.Virtual, source: "native"),
                new("food", "Same", categoryId: "food", kind: CatalogItemKind.Liquid),
                new("heavy", "Heavy food", categoryId: "food", nativeItemInfo: new ItemInfo { weight = 2.5f, value = 10 })
            ];
            Expect(items, Profile(Rule("Category", false, "tool", "food")),
                "item:tool", "item:food", "liquid:food", "item:heavy");
            Expect(items, Profile(Rule("RegistryOrder")), "item:food", "item:tool", "liquid:food", "item:heavy");
            Expect(items, Profile(Rule("RegistryOrder", true)), "item:heavy", "liquid:food", "item:tool", "item:food");
            Expect(items, Profile(Rule("Weight")), "item:heavy", "item:food", "item:tool", "liquid:food");

            if (Enum.IsDefined(ruleKind, "LiquidContents"))
            {
                var previousLiquids = Liquids.Registry;
                try
                {
                    Liquids.Registry = new Dictionary<string, LiquidType>
                    {
                        ["z-cleaner"] = new LiquidType { qualities = [new CraftingQuality("cleaning", 1f)] }
                    };
                    CatalogItem[] definitions =
                    [
                        new("plain"),
                        new("large-cell", nativeItemInfo: new BatteryInfo { maxCharge = 100f }),
                        new("empty", nativeItemInfo: new LiquidItemInfo { capacity = 400f }),
                        new("a-water", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality("water", 1f)]),
                        new("bottle", nativeItemInfo: new LiquidItemInfo
                        {
                            capacity = 250f, defaultContents = [new LiquidStack("z-cleaner", 40f)]
                        }),
                        new("b-water", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality("water", .5f)]),
                        new("small-cell", nativeItemInfo: new BatteryInfo { maxCharge = 25f })
                    ];
                    Expect(definitions, Profile(Rule("LiquidContents")),
                        "item:bottle", "liquid:a-water", "liquid:b-water", "item:empty", "item:plain", "item:large-cell", "item:small-cell");
                    Expect(definitions, Profile(Rule("LiquidTotal", true)),
                        "item:bottle", "item:empty", "item:plain", "item:large-cell", "liquid:a-water", "liquid:b-water", "item:small-cell");
                    Expect(definitions, Profile(Rule("LiquidCapacity")),
                        "item:bottle", "item:empty", "item:plain", "item:large-cell", "liquid:a-water", "liquid:b-water", "item:small-cell");
                    Expect(definitions, Profile(Rule("BatteryMaxCharge")),
                        "item:small-cell", "item:large-cell", "item:plain", "item:empty", "liquid:a-water", "item:bottle", "liquid:b-water");
                    Expect(definitions, Profile(Rule("BatteryCharge")), definitions.Select(item => item.BrowseId).ToArray());
                }
                finally { Liquids.Registry = previousLiquids; }
            }

            if (assembly.GetType("InventoryRuleSorter.RuleGraphV1") is { } graph)
                CheckGraphRoles(graph, (rows, rule, expected) => Expect(rows, Profile(rule), expected));

            var brokenRule = Rule("Id");
            // Force the actual provider comparison to throw after the profile has been bound.
            sortRule.GetField("<Kind>k__BackingField", Instance)!.SetValue(brokenRule, Enum.ToObject(ruleKind, int.MaxValue));
            CheckRecovery(nei, adapter, Profile(brokenRule), Profile(Rule("Id", true)), setProfile);
            CheckOrderPatterns(assembly, Profile(brokenRule), Profile(Rule("Category", false, "fluid", "solid")),
                Profile(Rule("RegistryOrder")), setProfile);
        }
        finally { setProfile.Invoke(null, [original]); }
    }

    private static void CheckOrderPatterns(Assembly assembly, object broken, object category, object registry, MethodInfo setProfile)
    {
        var adapter = RuleSort.Connect(assembly)!;
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("nei-sort-z", "Zulu", categoryId: "solid", source: "test.order"));
        catalog.RegisterItem(new CatalogItem("nei-sort-liquid", "Water", categoryId: "fluid", kind: CatalogItemKind.Liquid, source: "test.order"));
        catalog.RegisterItem(new CatalogItem("nei-sort-a", "Alpha", categoryId: "solid", source: "test.order"));
        catalog.RegisterItem(new CatalogItem("nei-sort-unencoded", categoryId: "fluid", source: "test.order"));
        const string zulu = "item:nei-sort-z", water = "liquid:nei-sort-liquid", alpha = "item:nei-sort-a", missing = "item:nei-sort-missing";
        var patterns = new[] { alpha, missing, zulu, water }.Select(id => new RecipePattern(id, "test.order", "fixture", "")).ToArray();
        var stock = new Dictionary<string, double>();
        var projection = new OrderPatternQuery();
        var browseItems = (IReadOnlyList<CatalogItem>)typeof(Catalog).GetProperty("BrowseItems", Instance)!.GetValue(catalog)!;
        IReadOnlyList<OrderPatternRow> Rows(string query = "", bool descending = false) =>
            projection.GetRows(catalog, patterns, stock, query, OrderPatternSort.Rules, descending,
                ruleSort: adapter, ruleItems: browseItems, view: OrderPatternView.Management);
        void Expect(IReadOnlyList<OrderPatternRow> rows, params string[] expected)
        {
            var actual = rows.Select(row => row.OutputId).ToArray();
            if (!actual.SequenceEqual(expected))
                throw new InvalidOperationException($"Expected order terminal rows [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}].");
        }

        setProfile.Invoke(null, [category]);
        var sorted = Rows();
        Expect(sorted, water, zulu, alpha, missing);
        if (!ReferenceEquals(sorted, Rows())) throw new InvalidOperationException("An unchanged rule profile should reuse the terminal view.");
        Expect(Rows(descending: true), alpha, zulu, water, missing);
        Expect(Rows("*liquid: | alpha"), water, alpha);
        setProfile.Invoke(null, [broken]);
        var fallback = Rows();
        Expect(fallback, alpha, missing, water, zulu);
        if (!ReferenceEquals(fallback, Rows())) throw new InvalidOperationException("A failed terminal sort should reuse the fallback.");
        setProfile.Invoke(null, [registry]);
        Expect(Rows(), zulu, water, alpha, missing);
    }

    private static void CheckGraphRoles(Type graphType, Action<CatalogItem[], object, string[]> expect)
    {
        const string tool = "nei-test-jig", material = "nei-test-stock", missing = "nei-test-unregistered";
        const string catalogTag = "nei-test-catalog-tag";
        var previousItems = Item.GlobalItems;
        var previousRecipes = Recipes.recipes;
        try
        {
            // Register NEI rows before the game definitions become available. Only NEI knows the tag.
            Item.GlobalItems = new Dictionary<string, ItemInfo>();
            Recipes.recipes = [];
            var catalog = new Catalog();
            CatalogItem[] rows =
            [
                new(missing), new(tool, kind: CatalogItemKind.Liquid), new(material), new(tool, tags: [catalogTag])
            ];
            foreach (var row in rows) catalog.RegisterItem(row);
            rows = rows.Select(row => catalog.TryGetItem(row.BrowseId, out var entry)
                ? entry : throw new InvalidOperationException("Missing catalog fixture: " + row.BrowseId)).ToArray();

            // Rewire one graph's If condition, building a fresh profile from each public BuildRule result.
            var graph = Activator.CreateInstance(graphType)!;
            var block = graphType.GetNestedType("Block")!;
            var add = graphType.GetMethod("Add", [block, typeof(float), typeof(float)])!;
            var predicate = graphType.GetMethod("AddPredicate", [typeof(string), typeof(string), typeof(string), typeof(float), typeof(float)])!;
            var connect = graphType.GetMethod("Connect", [typeof(int), typeof(int), typeof(int), typeof(int)])!;
            var buildRule = graphType.GetMethod("BuildRule", [typeof(string), typeof(string), typeof(bool)])!;
            int Add(string kind) => (int)add.Invoke(graph, [Enum.Parse(block, kind), 0f, 0f])!;
            int input = Add("Input"), branch = Add("If"), include = Add("Include");
            connect.Invoke(graph, [input, 0, branch, 0]);
            connect.Invoke(graph, [branch, 0, include, 0]);

            void ExpectGroup(string function, string value, params string[] expected)
            {
                int condition = (int)predicate.Invoke(graph, [function, value, "", 0f, 0f])!;
                connect.Invoke(graph, [condition, 0, branch, 1]);
                expect(rows, buildRule.Invoke(graph, [value, null, false])!, expected);
            }

            // NEI passes catalog tags straight to the sorter. Crafting-role rules are resolved by
            // the sorter through Unity's Resources API for registered game items, which cannot run
            // in a plain .NET host; those rules are covered by in-game verification instead.
            ExpectGroup("tag", catalogTag, "item:" + tool, "item:" + missing, "liquid:" + tool, "item:" + material);
        }
        finally
        {
            Recipes.recipes = previousRecipes;
            Item.GlobalItems = previousItems;
        }
    }

    private static void CheckRecovery(Assembly nei, object adapter, object broken, object repaired, MethodInfo setProfile)
    {
        var windowType = nei.GetType("NotEnoughItems.NeiWindow", throwOnError: true)!;
        var config = new ConfigFile(Path.Combine(Path.GetTempPath(), $"nei-sort-{Guid.NewGuid():N}.cfg"), false) { SaveOnConfigSet = false };
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("zeta", source: "zz.zeta.mod"));
        catalog.RegisterItem(new CatalogItem("alpha", source: "aa.alpha.mod"));
        var window = CreateRulesWindow(nei, adapter, config, catalog);
        var apply = windowType.GetMethod("ApplyFilter", Instance)!;
        var changed = windowType.GetMethod("RuleProfileChanged", Instance)!;
        var sorted = windowType.GetField("_sortedBrowseItems", Instance)!;

        setProfile.Invoke(null, [broken]);
        apply.Invoke(window, null);
        var fallback = (CatalogItem[])sorted.GetValue(window)!;
        // The catalog also holds the installed game's definitions, so compare only our two fixtures.
        ExpectRelative(fallback, before: "item:alpha", after: "item:zeta");
        if ((bool)changed.Invoke(window, null)! || windowType.GetProperty("EffectiveCatalogSort", Instance)!.GetValue(window)?.ToString() != "Rules")
            throw new InvalidOperationException("A failed profile should stay selected without retrying every repaint.");
        apply.Invoke(window, null);
        if (!ReferenceEquals(fallback, sorted.GetValue(window)))
            throw new InvalidOperationException("The fallback order should be cached for the failed profile.");

        setProfile.Invoke(null, [repaired]);
        if (!(bool)changed.Invoke(window, null)!)
            throw new InvalidOperationException("A replacement profile must invalidate the fallback.");
        apply.Invoke(window, null);
        ExpectRelative((CatalogItem[])sorted.GetValue(window)!, before: "item:zeta", after: "item:alpha");
    }

    private static object CreateRulesWindow(Assembly nei, object adapter, ConfigFile config, Catalog? catalog = null)
    {
        var windowType = nei.GetType("NotEnoughItems.NeiWindow", throwOnError: true)!;
        var plugin = RuntimeHelpers.GetUninitializedObject(nei.GetType("NotEnoughItems.Plugin", throwOnError: true)!);
        var window = Activator.CreateInstance(windowType, Instance, null, [plugin, config, config.ConfigFilePath + ".data"], null)!;
        var sortMode = windowType.GetField("_catalogSort", Instance)!.GetValue(window)!;
        var value = sortMode.GetType().GetProperty("Value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)!;
        value.SetValue(sortMode, Enum.Parse(value.PropertyType, "Rules"));
        windowType.GetField("_catalog", Instance)!.SetValue(window, catalog ?? new Catalog());
        windowType.GetField("_ruleSortTried", Instance)!.SetValue(window, true);
        windowType.GetField("_ruleSort", Instance)!.SetValue(window, adapter);
        return window;
    }

    // A profile whose fluid rule ranks fluids before solid items must not break NEI's mod groups.
    internal static void CatalogFallback()
    {
        string providerPath = Path.Combine(AppContext.BaseDirectory, "InventoryRuleSorter.dll");
        if (!File.Exists(providerPath)) return;
        var nei = typeof(CatalogItem).Assembly;
        var assembly = Assembly.LoadFrom(providerPath);
        var adapterType = nei.GetType("NotEnoughItems.RuleSort", throwOnError: true)!;
        var adapter = adapterType.GetMethod("Connect", Static, [typeof(Assembly)])!.Invoke(null, [assembly])
            ?? throw new InvalidOperationException("The installed Inventory Rule Sorter API did not match NEI's bridge.");
        var api = assembly.GetType("InventoryRuleSorter.InventorySortApi", throwOnError: true)!;
        var ruleKind = assembly.GetType("InventoryRuleSorter.RuleKind", throwOnError: true)!;
        if (!Enum.IsDefined(ruleKind, "LiquidContents")) return;
        var sortRule = assembly.GetType("InventoryRuleSorter.SortRule", throwOnError: true)!;
        var profileType = assembly.GetType("InventoryRuleSorter.SortProfile", throwOnError: true)!;
        var ruleConstructor = sortRule.GetConstructor([ruleKind, typeof(bool), typeof(IEnumerable<string>)])!;
        var profileConstructor = profileType.GetConstructor([typeof(IEnumerable<>).MakeGenericType(sortRule)])!;
        var setProfile = api.GetMethod("SetCurrentProfile")!;
        var original = api.GetMethod("GetCurrentProfile")!.Invoke(null, null);
        var rules = Array.CreateInstance(sortRule, 1);
        rules.SetValue(ruleConstructor.Invoke([Enum.Parse(ruleKind, "LiquidContents"), false, Array.Empty<string>()]), 0);
        var profile = profileConstructor.Invoke([rules]);
        setProfile.Invoke(null, [profile]);
        string path = Path.Combine(Path.GetTempPath(), $"nei-sort-fallback-{Guid.NewGuid():N}.cfg");
        try
        {
            var catalog = new Catalog();
            catalog.RegisterItem(new CatalogItem("part-a", source: "test.rule-fallback"));
            catalog.RegisterItem(new CatalogItem("fluid-z", kind: CatalogItemKind.Liquid, source: "test.rule-fallback"));
            catalog.RegisterItem(new CatalogItem("part-z", source: "test.rule-fallback"));
            catalog.RegisterItem(new CatalogItem("fluid-a", kind: CatalogItemKind.Liquid, source: "test.rule-fallback"));
            var window = CreateRulesWindow(nei, adapter, new ConfigFile(path, false) { SaveOnConfigSet = false }, catalog);
            var windowType = window.GetType();
            windowType.GetMethod("ApplyFilter", Instance)!.Invoke(window, null);
            var sorted = (CatalogItem[])windowType.GetField("_sortedBrowseItems", Instance)!.GetValue(window)!;
            var group = sorted.Where(item => item.Source.Equals("test.rule-fallback", StringComparison.OrdinalIgnoreCase)).ToArray();
            ExpectIds(group, "item:part-a", "item:part-z", "liquid:fluid-a", "liquid:fluid-z");
            int first = Array.IndexOf(sorted, group[0]), last = Array.IndexOf(sorted, group[^1]);
            if (last - first + 1 != group.Length || !sorted[first..(last + 1)].SequenceEqual(group))
                throw new InvalidOperationException("The rule fallback must keep each mod in one contiguous group.");

            // The profile ranks the fluids first; only NEI's fallback moves them behind the items.
            var providerOrder = (CatalogItem[])adapterType.GetMethod("Sort", Instance)!.Invoke(adapter, [group, profile, null])!;
            if (!providerOrder[0].IsLiquid)
                throw new InvalidOperationException("The liquid rule must rank the fixture fluid first.");
        }
        finally
        {
            setProfile.Invoke(null, [original]);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void ExpectRelative(IReadOnlyList<CatalogItem> items, string before, string after)
    {
        int first = -1, second = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].BrowseId == before) first = i;
            else if (items[i].BrowseId == after) second = i;
        }
        if (first < 0 || second < 0 || first >= second)
            throw new InvalidOperationException($"Expected {before} before {after}, got positions {first} and {second}.");
    }

    private static void ExpectIds(IEnumerable<CatalogItem> items, params string[] expected)
    {
        var actual = items.Select(item => item.BrowseId).ToArray();
        if (!actual.SequenceEqual(expected))
            throw new InvalidOperationException($"Expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}].");
    }
}
