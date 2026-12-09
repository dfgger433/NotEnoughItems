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
            if (!ReferenceEquals(getProfile.GetValue(adapter), profile))
                throw new InvalidOperationException("NEI must read the provider's current profile.");
            var sorted = (CatalogItem[])sort.Invoke(adapter, [items, profile, null])!;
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

            var brokenRule = Rule("Id");
            // Force the actual provider comparison to throw after the profile has been bound.
            sortRule.GetField("<Kind>k__BackingField", Instance)!.SetValue(brokenRule, Enum.ToObject(ruleKind, int.MaxValue));
            CheckRecovery(nei, adapter, Profile(brokenRule), Profile(Rule("Id", true)), setProfile);
        }
        finally { setProfile.Invoke(null, [original]); }
    }

    private static void CheckRecovery(Assembly nei, object adapter, object broken, object repaired, MethodInfo setProfile)
    {
        var windowType = nei.GetType("NotEnoughItems.NeiWindow", throwOnError: true)!;
        var plugin = RuntimeHelpers.GetUninitializedObject(nei.GetType("NotEnoughItems.Plugin", throwOnError: true)!);
        var config = new ConfigFile(Path.Combine(Path.GetTempPath(), $"nei-sort-{Guid.NewGuid():N}.cfg"), false) { SaveOnConfigSet = false };
        var window = Activator.CreateInstance(windowType, Instance, null, [plugin, config], null)!;
        var sortMode = windowType.GetField("_catalogSort", Instance)!.GetValue(window)!;
        var value = sortMode.GetType().GetProperty("Value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)!;
        value.SetValue(sortMode, Enum.Parse(value.PropertyType, "Rules"));
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("zeta", source: "example.mod"));
        catalog.RegisterItem(new CatalogItem("alpha"));
        windowType.GetField("_catalog", Instance)!.SetValue(window, catalog);
        windowType.GetField("_ruleSortTried", Instance)!.SetValue(window, true);
        windowType.GetField("_ruleSort", Instance)!.SetValue(window, adapter);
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
