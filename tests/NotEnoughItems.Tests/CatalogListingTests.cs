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
        string[] fullOrder = ["item:stone", "item:rope", "item:water", "item:cloth", "item:needle", "liquid:water"];
        Expect("", fullOrder);
        Expect("$craft -needle", "item:rope", "item:cloth");
        Expect("@CasualtiesUnknown &water", "item:water", "liquid:water");
        Expect("$craft | &water", "item:rope", "item:water", "item:cloth", "item:needle", "liquid:water");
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
            new("z-first-liquid", kind: CatalogItemKind.Liquid, source: "ZZ.FIRST"),
            new("zebra", source: "aa.zebra"),
            new("fallback", source: "Middle"),
            new("second", source: "zz.two"),
            new("prefix", source: "prefix"),
            new("zero", source: "zero"),
            new("padded", source: "padded"),
            new("suffix", source: "suffix"),
            new("a-after-by-input", source: "ZZ.FIRST"),
            new("later-liquid", kind: CatalogItemKind.Liquid, source: "zz.first")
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
            "item:native-stone", "item:prefix", "item:z-last-by-id", "item:a-after-by-input", "item:other",
            "item:zero", "item:second", "item:padded", "item:suffix", "item:tenth", "item:fallback", "item:zebra",
            "item:numeric-leading", "liquid:native-water", "liquid:z-first-liquid", "liquid:later-liquid"
        ];
        Expect("", fullOrder);
        // Removing the first match from an equally named mod preserves the order of its other matches.
        Expect("-$drop", fullOrder.Where(id => id != "item:z-last-by-id").ToArray());
        Expect("@ab", "item:z-last-by-id", "item:a-after-by-input", "item:other", "liquid:z-first-liquid", "liquid:later-liquid");
        Expect("@CasualtiesUnknown", "item:native-stone", "liquid:native-water");
        Expect("", fullOrder);

        void Expect(string query, params string[] expected)
        {
            var actual = CatalogListing.Filter(sorted, query, null, SourceName).Select(item => item.BrowseId).ToArray();
            if (!actual.SequenceEqual(expected))
                throw new InvalidOperationException($"Unexpected natural mod order for '{query}': {string.Join(", ", actual)}");
        }
    }

    internal static void SortModes()
    {
        CatalogItem[] items =
        [
            new("ten-fluid", "A0", kind: CatalogItemKind.Liquid, source: "mod.ten", tags: ["group2"]),
            new("late", "bolt 10", categoryId: "parts", tags: ["Group10", "GROUP2"]),
            new("untagged", "alpha", categoryId: "gear"),
            new("virtual", "Aardvark", categoryId: "gear", kind: CatalogItemKind.Virtual, tags: ["group2"]),
            new("native-fluid", "Zzz", kind: CatalogItemKind.Liquid),
            new("next-tag", "bolt 1", categoryId: "gear", tags: ["group10"]),
            new("early", "Bolt 2", categoryId: "Parts", tags: ["group2", "Group10"]),
            new("two-fluid", "A1", kind: CatalogItemKind.Liquid, source: "mod.two", tags: ["group1"]),
            new("tag:hidden", "Aardvark", kind: CatalogItemKind.Virtual, source: "native", tags: ["group2"])
        ];
        string SourceName(string source) => source switch
        {
            "mod.ten" => "Mod 10",
            "mod.two" => "Mod 2",
            _ => source
        };
        string[] liquidOrder = ["liquid:native-fluid", "liquid:two-fluid", "liquid:ten-fluid"];

        Expect(CatalogSortMode.Source, ["item:late", "item:untagged", "item:next-tag", "item:early", "virtual:virtual"]);
        Expect(CatalogSortMode.Name, ["virtual:virtual", "item:untagged", "item:next-tag", "item:early", "item:late"]);
        Expect(CatalogSortMode.Category, ["item:untagged", "item:next-tag", "item:early", "item:late", "virtual:virtual"]);
        Expect(CatalogSortMode.Tags, ["virtual:virtual", "item:early", "item:late", "item:next-tag", "item:untagged"]);

        void Expect(CatalogSortMode mode, string[] nonLiquidOrder)
        {
            var sorted = CatalogListing.Sort(items, SourceName, mode);
            string[] fullOrder = [.. nonLiquidOrder, .. liquidOrder];
            ExpectQuery("", fullOrder);
            // Search still matches secondary tags and liquid tags, retaining the active sort order.
            ExpectQuery("$group10", fullOrder.Where(id => id is "item:late" or "item:next-tag" or "item:early"));
            ExpectQuery("$group2", fullOrder.Where(id => id is "virtual:virtual" or "item:late" or "item:early" or "liquid:ten-fluid"));
            ExpectQuery("&tag:hidden", []);
            ExpectQuery("", fullOrder);

            void ExpectQuery(string query, IEnumerable<string> expected)
            {
                var actual = CatalogListing.Filter(sorted, query, null, SourceName).Select(item => item.BrowseId).ToArray();
                if (!actual.SequenceEqual(expected))
                    throw new InvalidOperationException($"Unexpected {mode} order for '{query}': {string.Join(", ", actual)}");
            }
        }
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
        if (!actual.Select(item => item.BrowseId).SequenceEqual(["item:z-tool", "item:a-fluid", "liquid:a-fluid"]) ||
            actual[0].DisplayName != "Updated tool" || actual[2].DisplayName != "Updated liquid")
            throw new InvalidOperationException("Browsing must preserve non-liquid registration order after updates and place liquids last.");
    }
}
