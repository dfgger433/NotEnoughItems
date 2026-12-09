using System.Reflection;
using NotEnoughItems;

internal static class RuleSortTests
{
    /// <summary>Binds the installed Inventory Rule Sorter and checks the adapter against a real profile.</summary>
    internal static void InstalledProvider()
    {
        var sortMode = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.CatalogSortMode")
            ?? throw new InvalidOperationException("The built plugin does not expose its catalog sort mode enum.");
        if (!Enum.GetNames(sortMode).Contains("Rules"))
            throw new InvalidOperationException("The built plugin's catalog sort mode does not include Rules.");

        if (RuleSort.Connect(typeof(RuleSortTests).Assembly) != null)
            throw new InvalidOperationException("An assembly without the sorter API must not bind.");

        string providerPath = Path.Combine(AppContext.BaseDirectory, "InventoryRuleSorter.dll");
        if (!File.Exists(providerPath)) return;
        var assembly = Assembly.LoadFrom(providerPath);
        var adapter = RuleSort.Connect(assembly)
            ?? throw new InvalidOperationException("The installed Inventory Rule Sorter API did not match NEI's bridge.");

        var ruleKind = assembly.GetType("InventoryRuleSorter.RuleKind")
            ?? throw new InvalidOperationException("The sorter did not expose RuleKind.");
        var sortRule = assembly.GetType("InventoryRuleSorter.SortRule")
            ?? throw new InvalidOperationException("The sorter did not expose SortRule.");
        var profileType = assembly.GetType("InventoryRuleSorter.SortProfile")
            ?? throw new InvalidOperationException("The sorter did not expose SortProfile.");
        var api = assembly.GetType("InventoryRuleSorter.InventorySortApi")
            ?? throw new InvalidOperationException("The sorter did not expose InventorySortApi.");
        var setProfile = api.GetMethod("SetCurrentProfile", BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException("The sorter did not expose SetCurrentProfile.");

        var ruleConstructor = sortRule.GetConstructor(new[] { ruleKind, typeof(bool), typeof(IEnumerable<string>) })
            ?? throw new InvalidOperationException("The sorter's ordered-value SortRule constructor changed.");
        var categoryRule = ruleConstructor.Invoke(new object?[]
        {
            Enum.Parse(ruleKind, "Category"), false, new[] { "tool", "food" }
        });
        var rules = Array.CreateInstance(sortRule, 1);
        rules.SetValue(categoryRule, 0);
        var profileConstructor = profileType.GetConstructor(new[] { typeof(IEnumerable<>).MakeGenericType(sortRule) })
            ?? throw new InvalidOperationException("The sorter's SortProfile constructor changed.");
        var profile = profileConstructor.Invoke(new object?[] { rules });
        setProfile.Invoke(null, new[] { profile });

        try
        {
            CatalogItem[] items =
            [
                new("food-a", "A food", categoryId: "food"),
                new("tool-b", "B tool", categoryId: "tool"),
                new("food-c", "C food", categoryId: "food"),
                // The game's native metadata stores weight as float; the sorter expects double?.
                new("food-d", "D food", categoryId: "food",
                    nativeItemInfo: new ItemInfo { weight = 2.5f, value = 10, category = "food" }),
                new("tag:hidden", kind: CatalogItemKind.Virtual, isVirtual: true, source: "native")
            ];
            var current = adapter.CurrentProfile
                ?? throw new InvalidOperationException("The adapter could not read the current sorter profile.");
            var sorted = adapter.Sort(items, current, null);
            if (!sorted.Select(item => item.Id).SequenceEqual(["tool-b", "food-a", "food-c", "food-d"]))
                throw new InvalidOperationException(
                    "The catalog must follow the sorter's rule profile and skip hidden entries: " +
                    string.Join(", ", sorted.Select(item => item.Id)));
        }
        finally
        {
            var empty = profileType.GetProperty("Empty", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                ?? throw new InvalidOperationException("The sorter did not expose the empty profile.");
            setProfile.Invoke(null, new[] { empty });
        }
    }
}
