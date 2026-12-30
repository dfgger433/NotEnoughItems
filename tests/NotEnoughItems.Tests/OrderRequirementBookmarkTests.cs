using System.Collections;
using System.Reflection;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class OrderRequirementBookmarkTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const string Page = "orders";
    private const string Target = "item:audit-press";
    private const int Quantity = 3;

    internal static void Run()
    {
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"nei-order-requirements-{Guid.NewGuid():N}"));
        try { Verify(directory.FullName); }
        finally { directory.Delete(recursive: true); }
    }

    private static void Verify(string directory)
    {
        const string quality = "audit-binding", tag = "audit-fiber";
        var catalog = new Catalog();
        var item = new RecipeIngredient("", 2.5f, qualityId: quality, requiredTag: tag,
            minimumCondition: .375f, ignoredItemId: "audit-frayed");
        typeof(RecipeIngredient).GetProperty("NoMaxCondition", Members)!.SetValue(item, true);
        var otherItem = new RecipeIngredient("", 4f, qualityId: quality, requiredTag: tag, ignoredItemId: "audit-brittle");
        var liquid = new RecipeIngredient("", 125.25f, isLiquid: true, qualityId: quality);
        catalog.RegisterItem(new CatalogItem("audit-fabric", tags: [tag], qualities: [new CraftingQuality(quality, 5f)]));
        var silk = new CatalogItem("audit-silk", tags: [tag], qualities: [new CraftingQuality(quality, 6f)]);
        catalog.RegisterItem(silk);
        catalog.RegisterItem(new CatalogItem("audit-solution", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality(quality, 1f)]));
        Check(catalog.GetMatchingItems(item).Any(i => i.BrowseId == "item:audit-fabric") &&
            catalog.GetMatchingItems(liquid).Any(i => i.BrowseId == "liquid:audit-solution"),
            "The catalog offers real examples of both kinds, but neither sample is carried or encoded.");

        object library = New("RecipePatternLibrary", directory);
        var press = new Formula("audit-make-press", "audit-shortages",
            [new("audit-resin", 12.75f, isLiquid: true), item, item, otherItem, liquid],
            [new("audit-press", 2)], source: "audit-shortages");
        catalog.RegisterRecipe(press);
        object?[] encode = [press, Target, null];
        Check((bool)Call(library, "TrySave", encode)!, $"Could not encode the test recipe: {encode[2]}");

        var stock = new Dictionary<string, int> { ["liquid:audit-resin"] = 5 };
        var planner = PluginType("PatternOrderPlanner").GetMethods(Static)
            .Single(m => m.Name == "Plan" && m.GetParameters().Length == 5);
        object plan = planner.Invoke(null, [catalog, library, Target, Quantity, stock])!;

        // Use the plugin's own BookmarkBook: the test project also source-links a separate copy.
        object book = New("BookmarkBook");
        var projection = PluginType("OrderShortageBookmarks");
        var sync = projection.GetMethod("Sync", Static)!;
        var toIngredient = projection.GetMethod("ToIngredient", Static)!;
        Check(sync.Invoke(null, [book, Page, Target, Quantity, plan])?.ToString() == "Changed",
            "Saving the order must create a group for the complete external bill.");
        string group = VerifyBook(book);
        string saved = (string)Call(book, "Serialize", (object?)null)!;
        var config = new BepInEx.Configuration.ConfigFile(Path.Combine(directory, "order.cfg"), false) { SaveOnConfigSet = false };
        var window = New("NeiWindow", null, config, directory);
        window.GetType().GetField("_catalog", Members)!.SetValue(window, catalog);
        var reloaded = Field<object>(window, "_book");
        Check((bool)Call(reloaded, "Load", saved, null)! && VerifyBook(reloaded) == group,
            "A saved group retains its identity and every row after reloading.");
        Check(sync.Invoke(null, [reloaded, "other-page", Target, Quantity, plan])?.ToString() == "Unchanged" &&
            Equals(Call(reloaded, "Serialize", (object?)null), saved), "Saving the same order again must not duplicate or rewrite the group.");

        Check((bool)Call(reloaded, "ToggleCollapsed", Page, group)! && !(bool)Call(reloaded, "IsChainEnabled", Page, group)!,
            "An order group expands without switching to chain mode.");
        var solids = Field<IEnumerable>(reloaded, "Entries").Cast<object>()
            .Where(e => Prop<bool>(e, "IsRequirement") && !Prop<bool>(e, "RequirementIsLiquid")).ToArray();
        Call(window, "SelectBookmarkVariant", solids[0], -1, silk);
        Check(solids.Length == 2 && solids.All(e => Equals(Call(e, "Variant", 0), silk.BrowseId)) &&
            Equals(Call(reloaded, "GetShortageCounts", Target, Quantity), (3, 1)),
            "Both order requirements with the same choices pin silk, leaving the liquid unselected.");
        Call(window, "SelectBookmarkVariant", solids[1], -1, silk);
        Check(Equals(Call(solids[0], "Variant", 0), silk.BrowseId) && Call(solids[1], "Variant", 0) == null,
            "Returning an order requirement to automatic leaves the other selection intact.");

        string VerifyBook(object savedBook)
        {
            var entries = Field<IEnumerable>(savedBook, "Entries").Cast<object>().ToArray();
            Check(entries.Length == 5 && Equals(Call(savedBook, "GetShortageCounts", Target, Quantity), (1, 3)),
                "The saved group has one concrete shortage and three unresolved requirements, plus the target bookmark.");
            string savedGroup = Prop<string>(entries[0], "Group");
            Check(savedGroup.Length > 0 && Prop<string>(entries[0], "Id") == Target && Field<int>(entries[0], "Quantity") == Quantity &&
                entries.All(entry =>
                Field<string>(entry, "Page") == Page && Prop<string>(entry, "Group") == savedGroup &&
                Prop<bool>(entry, "ShowQuantity") && Equals(Prop<object>(entry, "ShortageOrder"), null)),
                "The target leads one ordinary group and every saved quantity belongs to it.");
            Check((bool)Call(savedBook, "IsCollapsed", Page, savedGroup)!, "The order group starts collapsed and stays folded on reload.");
            var resin = entries.Single(entry => Prop<string>(entry, "Id") == "liquid:audit-resin");
            Check(Field<int>(resin, "Quantity") == 21,
                "The concrete shortage is 20.5 mL rounded up to 21 mL, not a bottle count.");
            VerifyRequirement(item, 4);
            VerifyRequirement(otherItem, 2);
            VerifyRequirement(liquid, 251);
            return savedGroup;

            void VerifyRequirement(RecipeIngredient expected, int units)
            {
                var row = entries.Where(entry => Prop<bool>(entry, "IsRequirement") && Prop<string>(entry, "Id") == expected.BrowseId)
                    .Select(entry => (Entry: entry, Ingredient: (RecipeIngredient?)toIngredient.Invoke(null, [entry])))
                    .SingleOrDefault(pair => pair.Ingredient?.IgnoredItemId == expected.IgnoredItemId);
                Check(row.Ingredient is { MatchesAny: true, ItemId: "" } actual && actual.IsLiquid == expected.IsLiquid &&
                    actual.Amount == expected.Amount && actual.QualityId == expected.QualityId && actual.RequiredTag == expected.RequiredTag &&
                    actual.MinimumCondition == expected.MinimumCondition && actual.NoMaxCondition == expected.NoMaxCondition &&
                    Prop<string>(row.Entry, "RequirementKey") == expected.BrowseId && Field<int>(row.Entry, "Quantity") == units,
                    $"{expected.BrowseId} (excluding '{expected.IgnoredItemId}') must retain its unbound predicate and {units} missing units.");
            }
        }
    }

    private static Type PluginType(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static object New(string name, params object?[] args) => Activator.CreateInstance(PluginType(name), Members, null, args, null)!;
    private static object? Call(object target, string method, params object?[] args) => target.GetType().GetMethod(method, Members)!.Invoke(target, args);
    private static T Prop<T>(object obj, string name) => (T)obj.GetType().GetProperty(name, Members)!.GetValue(obj)!;
    private static T Field<T>(object obj, string name) => (T)obj.GetType().GetField(name, Members)!.GetValue(obj)!;
    private static void Check(bool pass, string description) { if (!pass) throw new InvalidOperationException(description); }
}
