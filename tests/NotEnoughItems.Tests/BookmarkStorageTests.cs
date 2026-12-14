using System.Reflection;
using BepInEx.Configuration;
using Newtonsoft.Json.Linq;
using NotEnoughItems;

internal static class BookmarkStorageTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Type Window = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;

    internal static void Run()
    {
        CheckLocalDirectory();
        MigratesWholeBookWithoutChangingPatterns();
        StartsWithoutDataAndKeepsAnEmptyFile();
        ConvertsExistingFlatJsonAtStartup();
        FailedMigrationPreservesConfig();
        DamagedFileIsNotOverwritten();
    }

    private static void CheckLocalDirectory()
    {
        var library = typeof(Catalog).Assembly.GetType("NotEnoughItems.RecipePatternLibrary", true)!;
        string directory = (string)library.GetProperty("LocalDirectory", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        Check(directory == Path.Combine(Path.GetDirectoryName(Window.Assembly.Location)!, "Patterns"),
            "The production directory is Patterns next to the plugin DLL, not the config or game save directory.");
    }

    private static void MigratesWholeBookWithoutChangingPatterns()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        string patterns = Path.Combine(storage.Patterns, "patterns.json");
        const string emptyPatterns = "{\"format\":2,\"patterns\":[]}";
        File.WriteAllText(patterns, emptyPatterns);
        var original = new BookmarkBook();
        original.EnsurePage("独立页");
        original.EnsurePage("空页");
        original.ToggleCompact("空页");
        original.Add("独立页", "item:before", 1);
        original.Add("独立页", "item:missing", 7, "lot", showQuantity: true);
        var recipe = original.Add("独立页", "recipe/demo/press", 3, "lot", showRecipe: true, productId: "item:panel")!;
        recipe.SupplyOnly = true;
        original.SetVariant(recipe, 1, "item:alternate");
        original.SetIngredientOrder(recipe, [1, 0]);
        original.ToggleCollapsed("独立页", "lot");
        original.ToggleChain("独立页", "lot");
        original.SetFavoriteRoute("item:panel", "recipe/demo/press");
        original.ToggleFavoriteMaterial("item:favorite");
        original.UpdateSavedItems(id => id == "item:missing" ? new BookmarkBook.ItemSnapshot("旧物品", "旧模组") : null);
        var requirement = original.Add("独立页", "quality:filter:liquid:1", 500, "lot")!;
        requirement.IsRequirement = true;
        requirement.RequirementKey = "quality:filter:liquid:1";
        requirement.RequirementAmount = 1.5;
        requirement.RequirementCondition = "filter||0|0||0";
        requirement.RequirementIsLiquid = true;
        requirement.ShortageOrder = ("item:panel", 2);
        original.SetVariant(requirement, 0, "liquid:water");
        original.Add("独立页", "item:after", 1);
        string payload = original.Serialize();
        var config = storage.OpenConfig();
        config.Bind("NotEnoughItems", "HistoryStrip", true).Value = false;
        config.Bind("Bookmarks", "Entries", "").Value = payload;
        const string ignoredText = "nei3|P:0:0|E:0::item%3Aignored:1:0:::";
        File.WriteAllText(storage.LegacyText, ignoredText);

        var window = Open(storage, storage.OpenConfig());
        string json = File.ReadAllText(storage.Bookmarks);
        var root = JObject.Parse(json);
        Check(Snapshot(window) == payload && BookmarkBook.FromJson(json).Serialize() == payload,
            "Migration and JSON reload preserve the full book, including recipe settings, requirements, snapshots and favorites.");
        var entries = (JArray)root["entries"]!;
        var members = (JArray)entries[1]["group"]!;
        Check(json.Contains("\n  \"entries\": [") && json.Contains("旧物品") && json.Contains("独立页") && !json.Contains("%E7") &&
            (int?)root["format"] == 2 && root["groups"] == null && entries.Count == 3 && members.Count == 3 &&
            (string?)entries[0]["id"] == "item:before" && (string?)entries[2]["id"] == "item:after" &&
            (string?)entries[1]["uuid"] == "lot" && (bool?)entries[1]["display"]?["chain"] == true &&
            members.All(row => row["page"] == null && row["group"] == null) &&
            (int?)members[0]["quantity"] == 7 && (string?)members[0]["id"] == "item:missing" &&
            (string?)members[1]["variants"]?["1"] == "item:alternate" && (double?)members[2]["requirement"]?["amount"] == 1.5,
            "Indented JSON nests each group's contents and keeps its position between loose entries.");
        Check(File.ReadAllText(storage.LegacyText) == ignoredText && !File.ReadAllText(storage.ConfigPath).Contains("Entries =") &&
            !storage.OpenConfig().Bind("NotEnoughItems", "HistoryStrip", true).Value,
            "After JSON is created, only the migrated cfg entry is removed; TXT and other settings remain unchanged.");

        members[0]["quantity"] = 12;
        File.WriteAllText(storage.Bookmarks, root.ToString());
        storage.OpenConfig().Bind("Bookmarks", "Entries", "").Value = "0:item%3Astale-config";
        window = Open(storage, storage.OpenConfig());
        Toggle(window, "item:new");
        string saved = File.ReadAllText(storage.Bookmarks);
        Check((int?)JObject.Parse(saved)["entries"]?[1]?["group"]?[0]?["quantity"] == 12 &&
            Snapshot(Open(storage, storage.OpenConfig())) == Snapshot(window) && File.ReadAllText(patterns) == emptyPatterns &&
            File.ReadAllText(storage.LegacyText) == ignoredText && File.ReadAllText(storage.ConfigPath).Contains("item%3Astale-config"),
            "JSON wins over old cfg and text; subsequent edits persist only in JSON.");
    }

    private static void StartsWithoutDataAndKeepsAnEmptyFile()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        const string ignoredText = "nei3|P:0:0|E:0::item%3Astale:1:0:::";
        File.WriteAllText(storage.LegacyText, ignoredText);
        var window = Open(storage, storage.OpenConfig());
        Check(!File.Exists(storage.Bookmarks) && Snapshot(window) == new BookmarkBook().Serialize(),
            "A text file alone does not populate the book or create JSON.");
        Toggle(window, "item:temporary");
        Toggle(window, "item:temporary");
        storage.OpenConfig().Bind("Bookmarks", "Entries", "").Value = "0:item%3Astale-config";
        Check(((JArray)JObject.Parse(File.ReadAllText(storage.Bookmarks))["entries"]!).Count == 0 &&
            Snapshot(Open(storage, storage.OpenConfig())) == Snapshot(window) && File.ReadAllText(storage.LegacyText) == ignoredText,
            "Removing the final bookmark persists an empty JSON book and does not revive stale cfg or text entries.");
    }

    private static void ConvertsExistingFlatJsonAtStartup()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        const string flat = """
            {"format":1,"pages":[{"name":"0","display":{}}],"groups":[{"page":"0","id":"stable","display":{"chain":true}}],
             "entries":[{"page":"0","group":"stable","id":"item:a","quantity":2},{"page":"0","group":"stable","id":"item:b","quantity":3}],
             "favorites":[],"favoriteRoutes":{},"savedItems":{}}
            """;
        File.WriteAllText(storage.Bookmarks, flat);
        if (OperatingSystem.IsWindows())
        {
            using var locked = File.Open(storage.Bookmarks, FileMode.Open, FileAccess.Read, FileShare.Read);
            var loaded = Open(storage, storage.OpenConfig());
            Check(Snapshot(loaded).Contains("|G:0:stable:2|") && File.ReadAllText(storage.Bookmarks) == flat &&
                !Directory.EnumerateFiles(storage.Patterns, "*.tmp").Any(),
                "A failed replacement keeps the old file and the loaded book intact and cleans up temporary files.");
        }
        var window = Open(storage, storage.OpenConfig());
        var saved = JObject.Parse(File.ReadAllText(storage.Bookmarks));
        Check(Snapshot(window).Contains("|G:0:stable:2|") && (int?)saved["format"] == 2 &&
            (string?)saved["entries"]?[0]?["uuid"] == "stable" && (int?)saved["entries"]?[0]?["group"]?[1]?["quantity"] == 3,
            "Startup converts existing JSON before any edit, preserving the group UUID, settings and members.");

        string current = saved.ToString(Newtonsoft.Json.Formatting.None);
        File.WriteAllText(storage.Bookmarks, current);
        Check(Snapshot(Open(storage, storage.OpenConfig())) == Snapshot(window) && File.ReadAllText(storage.Bookmarks) == current,
            "An already converted file is not rewritten on a subsequent startup.");
    }

    private static void FailedMigrationPreservesConfig()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        const string payload = "nei3|P:0:0|G:0:group:0|E:0:group:item%3Alegacy:4:4:::";
        const string damaged = payload + "|broken";
        storage.OpenConfig().Bind("Bookmarks", "Entries", "").Value = damaged;
        var window = Open(storage, storage.OpenConfig());
        Toggle(window, "item:new");
        Check(!File.Exists(storage.Bookmarks) && File.ReadAllText(storage.ConfigPath).Contains(damaged),
            "A failed cfg conversion leaves the old data intact without creating a partial JSON file.");
        storage.OpenConfig().Bind("Bookmarks", "Entries", "").Value = payload;
        var expected = new BookmarkBook();
        expected.Load(payload);
        Check(Snapshot(Open(storage, storage.OpenConfig())) == expected.Serialize() && File.Exists(storage.Bookmarks),
            "A later startup can migrate the cfg after it is repaired.");
    }

    private static void DamagedFileIsNotOverwritten()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        const string text = "nei3|P:0:0|E:0::item%3Abackup:1:0:::";
        File.WriteAllText(storage.LegacyText, text);
        storage.OpenConfig().Bind("Bookmarks", "Entries", "").Value = text;
        foreach (string invalid in new[] { "{", "{\"format\":99}", "{\"format\":1,\"format\":1}",
            new BookmarkBook().ToJson().Replace("\"pages\": []", "\"pages\": [false]") })
        {
            File.WriteAllText(storage.Bookmarks, invalid);
            var window = Open(storage, storage.OpenConfig());
            Check(Snapshot(window) == new BookmarkBook().Serialize(), "Invalid JSON must not fall back to the old cfg or text file.");
            Toggle(window, "item:new");
            Check(File.ReadAllText(storage.Bookmarks) == invalid && File.ReadAllText(storage.LegacyText) == text &&
                File.ReadAllText(storage.ConfigPath).Contains(text), "Invalid JSON and both sources of old data must remain intact.");
        }
    }

    private static object Open(TestDirectory storage, ConfigFile config) =>
        Activator.CreateInstance(Window, Instance, null, [null, config, storage.Patterns], null)!;
    private static void Toggle(object window, string id) => Window.GetMethod("ToggleBookmark", Instance)!.Invoke(window, [id, 1]);
    private static string Snapshot(object window)
    {
        var book = Window.GetField("_book", Instance)!.GetValue(window)!;
        return (string)book.GetType().GetMethod("Serialize", Instance)!.Invoke(book, [null])!;
    }
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    internal sealed class TestDirectory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"nei-bookmarks-{Guid.NewGuid():N}"));
        internal string Patterns => Path.Combine(_root.FullName, "Patterns");
        internal string Bookmarks => Path.Combine(Patterns, "bookmarks.json");
        internal string LegacyText => Path.Combine(Patterns, "bookmarks.txt");
        internal string ConfigPath => Path.Combine(_root.FullName, "nei.cfg");
        internal ConfigFile OpenConfig(bool autosave = true) => new(ConfigPath, saveOnInit: false) { SaveOnConfigSet = autosave };
        internal void WriteBook(BookmarkBook book)
        {
            Directory.CreateDirectory(Patterns);
            File.WriteAllText(Bookmarks, book.ToJson());
        }
        public void Dispose() => _root.Delete(recursive: true);
    }
}
