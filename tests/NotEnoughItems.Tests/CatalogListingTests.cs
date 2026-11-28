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
        var sorted = CatalogListing.Sort(items);
        string[] fullOrder = ["item:stone", "item:rope", "item:water", "liquid:water", "item:cloth", "item:needle"];
        Expect("", fullOrder);
        Expect("$craft -needle", "item:rope", "item:cloth");
        Expect("@CasualtiesUnknown &water", "item:water", "liquid:water");
        Expect("$craft | &water", "item:rope", "item:water", "liquid:water", "item:cloth", "item:needle");
        Expect("", fullOrder); // Clearing a search restores the same order.
        Expect("meat"); // Internal tag requirements are not browsable.

        var modded = new CatalogItem("press", source: "forge.tools");
        string SourceName(string source) => source == "forge.tools" ? "Forge Guild Tools" : source;
        foreach (string query in new[] { "@forgeguildtools", "@\"Forge Guild Tools\"", "@forge.tools" })
        {
            var matches = CatalogListing.Filter([modded], query, null, SourceName);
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

    internal static void SourceOrder()
    {
        CatalogItem[] items =
        [
            new("tenth", source: "aa.ten"),
            new("z-last-by-id", source: "zz.first", tags: ["drop"]),
            new("native-water", kind: CatalogItemKind.Liquid, source: "Native"),
            new("other", source: "aa.second"),
            new("numeric-leading", source: "aa.digit"),
            new("native-stone"),
            new("a-first-by-id", kind: CatalogItemKind.Liquid, source: "ZZ.FIRST"),
            new("zebra", source: "aa.zebra"),
            new("fallback", source: "Middle"),
            new("second", source: "zz.two"),
            new("prefix", source: "prefix"),
            new("zero", source: "zero"),
            new("padded", source: "padded"),
            new("suffix", source: "suffix")
        ];
        string SourceName(string source) => source switch
        {
            "aa.ten" => "A10",
            "zz.first" or "ZZ.FIRST" => " a B ",
            "aa.second" => "Ab",
            "aa.digit" => "0Start",
            "aa.zebra" => "Zebra",
            "zz.two" => "A2",
            "prefix" => "a",
            "zero" => "A0",
            "padded" => "A02",
            "suffix" => "A02B10",
            "Middle" => " ",
            _ => source
        };

        var sorted = CatalogListing.Sort(items, SourceName);
        string[] fullOrder =
        [
            "liquid:native-water", "item:native-stone", "item:prefix", "item:z-last-by-id", "liquid:a-first-by-id",
            "item:other", "item:zero", "item:second", "item:padded", "item:suffix", "item:tenth", "item:fallback",
            "item:zebra", "item:numeric-leading"
        ];
        Expect("", fullOrder);
        // Hiding the first item of an equally named mod must not move the rest of its group.
        Expect("-$drop", fullOrder.Where(id => id != "item:z-last-by-id").ToArray());
        Expect("@ab", "item:z-last-by-id", "liquid:a-first-by-id", "item:other");
        Expect("@CasualtiesUnknown", "liquid:native-water", "item:native-stone");
        Expect("", fullOrder);

        void Expect(string query, params string[] expected)
        {
            var actual = CatalogListing.Filter(sorted, query, null, SourceName).Select(item => item.BrowseId).ToArray();
            if (!actual.SequenceEqual(expected))
                throw new InvalidOperationException($"Unexpected natural mod order for '{query}': {string.Join(", ", actual)}");
        }
    }

    internal static void SourceIdOrder()
    {
        CatalogItem[] items =
        [
            new("z-last", source: "z.mod"),
            new("native-z", source: "native"),
            new("z-last", source: "a.mod"),
            new("a-first", source: "a.mod"),
            new("liquid", kind: CatalogItemKind.Liquid, source: "a.mod"),
            new("native-a"),
            new("b-mod", source: "B.mod"),
            new("tie-first", source: "tie.mod"),
            new("tie-second", source: "TIE.MOD")
        ];
        var sorted = CatalogListing.Sort(items, _ => "Ignored display name", CatalogSortMode.SourceId);
        string[] expected =
        [
            "item:native-a", "item:native-z", "item:a-first", "liquid:liquid", "item:z-last",
            "item:b-mod", "item:tie-first", "item:tie-second", "item:z-last"
        ];
        if (!sorted.Select(item => item.BrowseId).SequenceEqual(expected))
            throw new InvalidOperationException($"Unexpected source-ID order: {string.Join(", ", sorted.Select(item => item.BrowseId))}");

        var filtered = CatalogListing.Filter(sorted, "-a-first", null);
        if (filtered.Any(item => item.Id == "a-first") ||
            !filtered.Select(item => item.BrowseId).SequenceEqual(expected.Where(id => id != "item:a-first")))
            throw new InvalidOperationException("Filtering must preserve source-ID order.");
    }

    internal static void BrowseSnapshot()
    {
        const string source = "test.provider-order";
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("z-tool", source: source));
        catalog.RegisterItem(new CatalogItem("other-tool", source: "test.other-provider"));
        catalog.RegisterItem(new CatalogItem("a-fluid", kind: CatalogItemKind.Liquid, source: source));
        catalog.RegisterItem(new CatalogItem("a-fluid", source: source));
        catalog.RegisterItem(new CatalogItem("z-tool", "Updated tool", source: source));
        catalog.RegisterItem(new CatalogItem("a-fluid", "Updated liquid", kind: CatalogItemKind.Liquid, source: source));
        catalog.Refresh();

        var browseItems = (IReadOnlyList<CatalogItem>)typeof(Catalog)
            .GetProperty("BrowseItems", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(catalog)!;
        var actual = CatalogListing.Filter(CatalogListing.Sort(browseItems), "@" + source, null);
        if (!actual.Select(item => item.BrowseId).SequenceEqual(["item:z-tool", "liquid:a-fluid", "item:a-fluid"]) ||
            actual[0].DisplayName != "Updated tool" || actual[1].DisplayName != "Updated liquid")
            throw new InvalidOperationException("Browsing must keep provider registration order, even when entries are updated.");
    }
}
