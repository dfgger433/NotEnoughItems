using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using CUCoreLib.Data;
using NotEnoughItems;
using UnityEngine.Tilemaps;

internal static class CatalogListingTests
{
    internal static void Run()
    {
        CatalogItem[] items =
        [
            new("stone"),
            new("rope", categoryId: "craft"),
            new("water"),
            new("water", categoryId: "Liquid", kind: CatalogItemKind.Liquid, tags: ["craft"]),
            new("cloth", categoryId: "craft"),
            new("needle", categoryId: "craft"),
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

        var readTags = typeof(Catalog).GetMethod("ReadTags", BindingFlags.Static | BindingFlags.NonPublic)!;
        var uninitialized = new ItemInfo { category = "Tools", tags = " metal, craft " };
        var rawTags = (IEnumerable<string>)readTags.Invoke(null, [uninitialized])!;
        var fromRegistry = new CatalogItem("registry-tool", categoryId: uninitialized.category, tags: rawTags);
        if (!CatalogListing.Filter([fromRegistry], "craft", null).SequenceEqual([fromRegistry]) ||
            CatalogListing.Filter([fromRegistry], "$craft", null).Length != 0 ||
            !CatalogListing.Filter([fromRegistry], "$tool", null).SequenceEqual([fromRegistry]))
            throw new InvalidOperationException("Raw tags remain in plain search, but only the registry category can satisfy a $ term.");

        DescriptionIndex();

        void Expect(string query, params string[] expected)
        {
            var actual = CatalogListing.Filter(sorted, query, null).Select(item => item.BrowseId).ToArray();
            if (!actual.SequenceEqual(expected))
                throw new InvalidOperationException($"Unexpected catalog order for '{query}': {string.Join(", ", actual)}");
        }
    }

    internal static void WorldItems()
    {
        const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
        var assembly = typeof(Catalog).Assembly;
        var windowType = assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var plugin = RuntimeHelpers.GetUninitializedObject(assembly.GetType("NotEnoughItems.Plugin", true)!);
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"nei-world-items-{Guid.NewGuid():N}"));
        string path = Path.Combine(directory.FullName, "test.cfg");
        var previousWorld = WorldGeneration.world;
        var previousLanguage = Locale.currentLang;
        try
        {
            var config = new ConfigFile(path, false);
            var window = Activator.CreateInstance(windowType, instance, null, [plugin, config, directory.FullName], null)!;
            FieldInfo Field(string name) => windowType.GetField(name, instance)!;
            var setting = (ConfigEntry<bool>)Field("_showWorldItems").GetValue(window)!;
            bool Reload() => new ConfigFile(path, false).Bind("NotEnoughItems", "ShowWorldItems", !setting.Value).Value;
            var catalog = new Catalog();
            catalog.RegisterItem(new CatalogItem("medcrate", source: "test"));
            Field("_catalog").SetValue(window, catalog);
            Field("_query").SetValue(window, "世界物品 | &medcrate");
            var apply = windowType.GetMethod("ApplyFilter", instance)!;
            CatalogItem[] Filter()
            {
                apply.Invoke(window, null);
                return (CatalogItem[])Field("_filtered").GetValue(window)!;
            }

            Locale.currentLang = new Language
            {
                other = new() { ["lightrock"] = "轻质岩" },
                buildings = new() { ["medcrate"] = "医疗箱", ["medcratedsc"] = "药品", ["medcratedsc2"] = "已打开", ["orphan"] = "属性" }
            };
            var tile = (Tile)RuntimeHelpers.GetUninitializedObject(typeof(Tile));
            var world = (WorldGeneration)RuntimeHelpers.GetUninitializedObject(typeof(WorldGeneration));
            world.specialNullTile = (Tile)RuntimeHelpers.GetUninitializedObject(typeof(Tile));
            world.tiles = [tile, tile, null!, world.specialNullTile];
            WorldGeneration.world = world;
            if (setting.Value || Filter() is not [{ BrowseId: "item:medcrate" }])
                throw new InvalidOperationException("Scenery should be hidden by default without hiding a same-ID physical item.");
            int revision = catalog.Revision;
            Field("_page").SetValue(window, 3);
            setting.Value = true;
            if (!Reload() || Field("_catalogFilterDirty").GetValue(window) is not true || Field("_page").GetValue(window) is not 0)
                throw new InvalidOperationException("Enabling scenery must persist and invalidate the current page immediately.");
            var enabled = Filter();
            if (enabled.Length != 3 || enabled.Count(item => item.IsVirtual) != 2 ||
                CatalogListing.Filter(enabled, "$Block 轻质岩", null) is not [{ BrowseId: "virtual:block:1", Source: "native" }] ||
                CatalogListing.Filter(enabled, "医疗箱 #药品", null) is not [{ BrowseId: "virtual:building:medcrate" }] ||
                catalog.TryGetItem("virtual:block:1", out _) || catalog.Revision != revision)
                throw new InvalidOperationException("Show only real blocks and named objects, not air, placeholder tiles, descriptions or properties.");
            var sorted = Field("_sortedBrowseItems").GetValue(window);
            if (!Filter().SequenceEqual(enabled) || !ReferenceEquals(sorted, Field("_sortedBrowseItems").GetValue(window)))
                throw new InvalidOperationException("Searching again must reuse the world snapshot and sorted entries.");
            WorldGeneration.world = null;
            if (Filter().Any(item => item.CategoryId == "Block"))
                throw new InvalidOperationException("Changing worlds must discard stale tiles.");
            WorldGeneration.world = world;
            if (Filter().Length != 3) throw new InvalidOperationException("Blocks should appear when the world becomes available.");
            CheckBlockSources(tile);
            setting.Value = false;
            if (Reload() || Field("_catalogFilterDirty").GetValue(window) is not true || Filter() is not [{ BrowseId: "item:medcrate" }])
                throw new InvalidOperationException("Disabling scenery must restore the original results and survive reload.");
        }
        finally
        {
            WorldGeneration.world = previousWorld;
            Locale.currentLang = previousLanguage;
            directory.Delete(recursive: true);
        }
    }

    private static void CheckBlockSources(Tile tile)
    {
        // TileRegistry initializes Harmony in Unity. Supply the registered definition directly offline.
        const string content = "com.mineralexpansion.content";
        var create = typeof(Catalog).Assembly.GetType("NotEnoughItems.WorldCatalog", true)!
            .GetMethod("CreateBlock", BindingFlags.Static | BindingFlags.NonPublic)!;
        CatalogItem Block(CustomTileDefinition? definition, string? owner) =>
            (CatalogItem)create.Invoke(null, [(ushort)199, "铬铁矿脉（Cr）", tile, definition, owner])!;
        var ore = new CustomTileDefinition { ID = "chromiumore", CustomData = new() };
        if (Block(null, null) is not { Id: "block:199", Source: "native" } || Block(ore, null).Source != "CUCoreLib")
            throw new InvalidOperationException("Only registered blocks should fall back to CUCoreLib, regardless of index.");
        if (Block(new CustomTileDefinition { ID = " " }, "example.provider").Id != "block:199")
            throw new InvalidOperationException("A missing registration ID must leave the block index usable.");
        ore.CustomData["mineral.ownerModGuid"] = " ";
        if (Block(ore, "example.provider") is not { Id: "block:chromiumore", Source: "example.provider" })
            throw new InvalidOperationException("Empty metadata must not hide the tile registration ID or owner.");
        ore.CustomData["mineral.ownerModGuid"] = content;
        var mineral = Block(ore, "example.provider");
        string SourceName(string id) => id == content ? "Mineral Expansion Content" : id;
        if (mineral.Id != "block:chromiumore" || mineral.BrowseId != "virtual:block:199" ||
            CatalogListing.Filter([mineral], "chromiumore &block:chromiumore", null).Length != 1 ||
            CatalogListing.Filter([mineral], "block:199 &199", null).Length != 1 ||
            CatalogListing.Filter([mineral], "&铬铁矿脉", null).Length != 0)
            throw new InvalidOperationException("Show the registered tile ID and keep the runtime index searchable without treating names as IDs.");
        if (mineral.Source != content ||
            CatalogListing.Filter([mineral], "@" + content, null).Length != 1 ||
            CatalogListing.Filter([mineral], "@MineralExpansionContent $Block", null, SourceName).Length != 1 ||
            CatalogListing.Filter([mineral], "@CasualtiesUnknown", null).Length != 0)
            throw new InvalidOperationException("A mineral belongs to the content mod, not the shared registrar or the base game.");
    }

    private static void DescriptionIndex()
    {
        var items = Enumerable.Range(0, 96).Select(i => new CatalogItem($"tool-{i}", description: "Original <b>note</b>.")).ToArray();
        var calls = new Dictionary<CatalogItem, int>();
        string detail = "First";
        var index = new DescriptionSearchIndex(item =>
        {
            calls[item] = calls.GetValueOrDefault(item) + 1;
            return detail + " <color=green>detail</color>.";
        });

        foreach (var item in items)
        {
            string initial = index.Get(item);
            if (initial != "Original note." || index.Get(item) != initial)
                throw new InvalidOperationException("Pending descriptions must already expose the plain catalog description on every lookup.");
        }
        if (calls.Count != 0 || index.Advance() || calls.Count == 0 || calls.Count == items.Length)
            throw new InvalidOperationException("Looking up descriptions must defer expansion, and a large queue must span frames.");
        int remainingFrames = items.Length;
        while (!index.Advance())
            if (--remainingFrames == 0) throw new InvalidOperationException("The description queue never published its completed batch.");
        foreach (var item in items)
        {
            var text = index.Get(item);
            if (!text.Contains("Original note.") || !text.Contains("First detail.") || text.Contains('<'))
                throw new InvalidOperationException($"Missing or unstripped description for {item.Id}: {text}");
        }
        if (index.Advance() || calls.Count != items.Length || calls.Values.Any(n => n != 1))
            throw new InvalidOperationException("Repeated lookups must reuse each completed description without scheduling another update.");

        var pending = new CatalogItem("pending");
        index.Get(pending);
        detail = "Second";
        index.Clear();
        if (index.Advance() || calls.ContainsKey(pending) || index.Get(items[0]).Contains("First detail.") ||
            !index.Advance() || !index.Get(items[0]).Contains("Second detail.") || calls[items[0]] != 2)
            throw new InvalidOperationException("Clearing for a new catalog or locale must discard pending work and regenerate cached text.");
    }

    internal static void SourceOrder()
    {
        CatalogItem[] items =
        [
            new("tenth", source: "aa.ten"),
            new("z-last-by-id", source: "zz.first", categoryId: "drop"),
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
            "liquid:native-water", "item:native-stone", "item:prefix", "item:z-last-by-id", "liquid:z-first-liquid",
            "item:a-after-by-input", "liquid:later-liquid", "item:other", "item:zero", "item:second", "item:padded",
            "item:suffix", "item:tenth", "item:fallback", "item:zebra", "item:numeric-leading"
        ];
        Expect("", fullOrder);
        // Removing the first match from an equally named mod preserves the order of its other matches.
        Expect("-$drop", fullOrder.Where(id => id != "item:z-last-by-id").ToArray());
        Expect("@ab", "item:z-last-by-id", "liquid:z-first-liquid", "item:a-after-by-input", "liquid:later-liquid", "item:other");
        Expect("@CasualtiesUnknown", "liquid:native-water", "item:native-stone");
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
            new("ten-fluid", "Aa", kind: CatalogItemKind.Liquid, source: "mod.ten", tags: ["group2"]),
            new("ten-tool", "Aardwolf", categoryId: "gear", source: "mod.ten"),
            new("late", "bolt 10", categoryId: "parts", tags: ["Group10", "GROUP2"]),
            new("untagged", "Zipper", categoryId: "gear"),
            new("virtual", "Aardvark", categoryId: "gear", kind: CatalogItemKind.Virtual, source: "native", tags: ["group2"]),
            new("native-fluid", "bolt 02", categoryId: "Liquid", kind: CatalogItemKind.Liquid),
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
        var listing = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.CatalogListing", throwOnError: true)!;
        var sort = listing.GetMethod("Sort", BindingFlags.Static | BindingFlags.NonPublic)!;
        var sortModeType = sort.GetParameters()[2].ParameterType;

        Expect(CatalogSortMode.Source,
            ["item:late", "item:untagged", "virtual:virtual", "liquid:native-fluid", "item:next-tag", "item:early",
                "liquid:two-fluid", "liquid:ten-fluid", "item:ten-tool"]);
        Expect(CatalogSortMode.Name,
            ["virtual:virtual", "item:next-tag", "liquid:native-fluid", "item:early", "item:late", "item:untagged",
                "liquid:two-fluid", "liquid:ten-fluid", "item:ten-tool"]);
        string[] categoryOrder =
            ["item:next-tag", "item:untagged", "item:early", "item:late", "liquid:native-fluid", "virtual:virtual",
                "liquid:two-fluid", "item:ten-tool", "liquid:ten-fluid"];
        Expect(CatalogSortMode.Category, categoryOrder);
        Expect(CatalogSortMode.Tags, categoryOrder);

        void Expect(CatalogSortMode mode, string[] fullOrder)
        {
            // Test the built plugin, not just the linked copy of the sorting source.
            var sorted = (CatalogItem[])sort.Invoke(null, [items, (Func<string, string>)SourceName,
                Enum.Parse(sortModeType, mode.ToString())])!;
            // Check consecutive groups, not just distinct sources: a repeated source means its group was split.
            var sourceComparer = StringComparer.OrdinalIgnoreCase;
            var groupOrder = sorted.Where((item, index) => index == 0 || !sourceComparer.Equals(item.Source, sorted[index - 1].Source))
                .Select(item => item.Source);
            if (!groupOrder.SequenceEqual(["native", "mod.two", "mod.ten"], sourceComparer))
                throw new InvalidOperationException($"{mode} must keep the same contiguous source groups: {string.Join(", ", groupOrder)}");

            ExpectQuery("", fullOrder);
            // A category filter retains the active sort order and excludes entries with only matching tags.
            ExpectQuery("$parts | $liquid", fullOrder.Where(id => id is "item:late" or "item:early" or "liquid:native-fluid"));
            ExpectQuery("$gear", fullOrder.Where(id => id is "item:ten-tool" or "virtual:virtual" or "item:untagged" or "item:next-tag"));
            ExpectQuery("$group2", []);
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

    internal static void RuleFallback()
    {
        var listing = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.CatalogListing", throwOnError: true)!;
        var fallback = listing.GetMethod("ApplyRuleFallback", BindingFlags.Static | BindingFlags.NonPublic)!;

        CatalogItem[] providerOrder =
        [
            // The provider's rules interleave the mods it groups and rank a fluid first.
            new("one-fluid", kind: CatalogItemKind.Liquid, source: "mod.one"),
            new("one-tool", source: "mod.one"),
            new("two-fluid", kind: CatalogItemKind.Liquid, source: "mod.two"),
            new("two-tool", source: "mod.two"),
            new("one-extra", source: "MOD.ONE"),
            new("native-fluid", kind: CatalogItemKind.Liquid, source: "native"),
            new("native-tool", source: "native"),
            new("tag:hidden", kind: CatalogItemKind.Virtual, source: "native")
        ];
        Expect(providerOrder,
            ["item:one-tool", "item:one-extra", "liquid:one-fluid",
             "item:two-tool", "liquid:two-fluid", "item:native-tool", "liquid:native-fluid"]);

        // Without fluids the fallback still restores one contiguous group per mod, in first-appearance order.
        Expect([new CatalogItem("first", source: "b.mod"), new("second"), new("third", source: "b.mod"), new("fourth")],
            ["item:first", "item:third", "item:second", "item:fourth"]);
        Expect(Array.Empty<CatalogItem>(), []);

        void Expect(CatalogItem[] ordered, string[] expected)
        {
            var actual = ((CatalogItem[])fallback.Invoke(null, [ordered])!).Select(item => item.BrowseId).ToArray();
            if (!actual.SequenceEqual(expected))
                throw new InvalidOperationException($"Unexpected rule fallback order: {string.Join(", ", actual)}");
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
        if (!actual.Select(item => item.BrowseId).SequenceEqual(["item:z-tool", "liquid:a-fluid", "item:a-fluid"]) ||
            actual[0].DisplayName != "Updated tool" || actual[1].DisplayName != "Updated liquid")
            throw new InvalidOperationException("Browsing must preserve registration order for both items and liquids after updates.");
    }
}
