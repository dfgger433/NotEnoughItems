using System.Reflection;
using NotEnoughItems;

internal static class CatalogListingTests
{
    internal static void Run()
    {
        CatalogItem[] items =
        [
            new("stone"),
            new("rope", tags: ["craft"]),
            new("water"),
            new("water", kind: CatalogItemKind.Liquid),
            new("cloth", tags: ["craft"]),
            new("needle", tags: ["craft"]),
            new("tag:meat", "Meat-tagged item", kind: CatalogItemKind.Virtual, isVirtual: true, source: "native")
        ];
        var sorted = CatalogListing.Sort(items).ToArray();
        string[] fullOrder = ["item:cloth", "item:needle", "item:rope", "item:stone", "item:water", "liquid:water"];
        Expect("", fullOrder);
        Expect("$craft -needle", "item:cloth", "item:rope");
        Expect("@CasualtiesUnknown &water", "item:water", "liquid:water");
        Expect("$craft | &water", "item:cloth", "item:needle", "item:rope", "item:water", "liquid:water");
        Expect("", fullOrder); // Clearing a search restores the same order.
        Expect("meat"); // Internal tag requirements are not browsable.

        var modded = new CatalogItem("press", source: "forge.tools");
        string SourceName(string source) => source == "forge.tools" ? "Forge Guild Tools" : source;
        foreach (string query in new[] { "@forgeguildtools", "@\"Forge Guild Tools\"", "@forge.tools" })
        {
            var matches = CatalogListing.Filter(sorted.Append(modded), query, null, SourceName);
            if (!matches.SequenceEqual([modded]))
                throw new InvalidOperationException($"'{query}' must recognize only the mod's display name or registered source.");
        }

        void Expect(string query, params string[] expected)
        {
            var actual = CatalogListing.Filter(sorted, query, null).Select(item => item.BrowseId).ToArray();
            if (!actual.SequenceEqual(expected))
                throw new InvalidOperationException($"Unexpected catalog order for '{query}': {string.Join(", ", actual)}");
        }
    }

    internal static void DefaultSort()
    {
        CatalogItem[] items =
        [
            new("a-first-id", "Alpha", source: "mod2"),
            new("id2", "First in display order", source: "mod10"),
            new("native-stone"),
            new("same", "Zulu", kind: CatalogItemKind.Liquid, source: "mod10"),
            new("same", "Alpha", source: "mod10"),
            new("id10", "Last in display order", source: "mod10", kind: CatalogItemKind.Liquid),
            new("native-oil", kind: CatalogItemKind.Liquid, source: "Native"),
            new("id1", source: "0.mod")
        ];
        string SourceName(string source) => source switch
        {
            "mod2" => "Alpha Tools",
            "mod10" => "Zulu Tools",
            _ => source
        };

        var sorted = CatalogListing.Sort(items).ToArray();
        string[] fullOrder =
        [
            "liquid:native-oil", "item:native-stone", "item:id1", "liquid:id10", "item:id2",
            "liquid:same", "item:same", "item:a-first-id"
        ];
        Expect("", fullOrder);
        Expect("@tools -&id2", "liquid:id10", "liquid:same", "item:same", "item:a-first-id");
        Expect("", fullOrder);

        // With the same source and ID, reversing load order reverses the tie, not the other keys.
        if (!CatalogListing.Sort(items.Reverse()).Select(item => item.BrowseId).SequenceEqual(
            ["liquid:native-oil", "item:native-stone", "item:id1", "liquid:id10", "item:id2",
             "item:same", "liquid:same", "item:a-first-id"]))
            throw new InvalidOperationException("Catalog sort ties must retain load order, not a kind or display-name priority.");

        void Expect(string query, params string[] expected)
        {
            var actual = CatalogListing.Filter(sorted, query, null, SourceName).Select(item => item.BrowseId).ToArray();
            if (!actual.SequenceEqual(expected))
                throw new InvalidOperationException($"Unexpected default NEI order for '{query}': {string.Join(", ", actual)}");
        }
    }

    internal static void BrowseSnapshot()
    {
        const string source = "test.provider-order";
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("z-tool", source: source));
        catalog.RegisterItem(new CatalogItem("a-fluid", kind: CatalogItemKind.Liquid, source: source));
        catalog.RegisterItem(new CatalogItem("a-fluid", source: source));
        catalog.RegisterItem(new CatalogItem("other-tool", source: "test.other-provider"));
        catalog.RegisterItem(new CatalogItem("z-tool", "Updated tool", source: source));
        catalog.RegisterItem(new CatalogItem("a-fluid", "Updated liquid", kind: CatalogItemKind.Liquid, source: source));
        catalog.Refresh();

        var browseItems = (IReadOnlyList<CatalogItem>)typeof(Catalog)
            .GetProperty("BrowseItems", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(catalog)!;
        var actual = CatalogListing.Filter(browseItems, "@" + source, null);
        if (!actual.Select(item => item.BrowseId).SequenceEqual(["liquid:a-fluid", "item:a-fluid", "item:z-tool"]) ||
            actual[0].DisplayName != "Updated liquid" || actual[2].DisplayName != "Updated tool")
            throw new InvalidOperationException("The browse snapshot must apply the NEI order and preserve ties across provider updates.");
    }
}
