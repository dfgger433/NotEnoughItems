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
        FailedMigrationPreservesTextFile();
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
        string payload = original.Serialize();
        var config = storage.OpenConfig();
        Open(storage, config); // Bind the rest of the ordinary settings before comparing the config bytes.
        config.Bind("NotEnoughItems", "HistoryStrip", true).Value = false;
        config.Bind("Bookmarks", "Entries", "").Value = "0:item%3Astale-config";
        string oldConfig = File.ReadAllText(storage.ConfigPath);
        File.WriteAllText(storage.LegacyText, payload);

        var migrationConfig = storage.OpenConfig(autosave: false);
        var window = Open(storage, migrationConfig);
        string json = File.ReadAllText(storage.Bookmarks);
        var root = JObject.Parse(json);
        Check(Snapshot(window) == payload && BookmarkBook.FromJson(json).Serialize() == payload,
            "Migration and JSON reload preserve the full book, including recipe settings, requirements, snapshots and favorites.");
        Check(json.Contains("\n  \"entries\": [") && json.Contains("旧物品") && json.Contains("独立页") && !json.Contains("%E7") &&
            (int?)root["entries"]?[0]?["quantity"] == 7 && (string?)root["entries"]?[0]?["id"] == "item:missing" &&
            (string?)root["entries"]?[1]?["variants"]?["1"] == "item:alternate" && (double?)root["entries"]?[2]?["requirement"]?["amount"] == 1.5,
            "The file contains indented JSON with native numbers, named fields, and literal Unicode, not a wrapped legacy payload.");
        Check(File.ReadAllText(storage.LegacyText) == payload && File.ReadAllText(storage.ConfigPath) == oldConfig &&
            migrationConfig.Bind("Bookmarks", "Entries", "").Value == "0:item%3Astale-config" &&
            !migrationConfig.Bind("NotEnoughItems", "HistoryStrip", true).Value,
            "Migration leaves both the original text file and unrelated config untouched.");

        root["entries"]![0]!["quantity"] = 12;
        File.WriteAllText(storage.Bookmarks, root.ToString());
        window = Open(storage, storage.OpenConfig());
        Toggle(window, "item:new");
        string saved = File.ReadAllText(storage.Bookmarks);
        Check((int?)JObject.Parse(saved)["entries"]?[0]?["quantity"] == 12 &&
            Snapshot(Open(storage, storage.OpenConfig())) == Snapshot(window) && File.ReadAllText(patterns) == emptyPatterns &&
            File.ReadAllText(storage.LegacyText) == payload, "JSON wins over old text; subsequent edits persist only in JSON.");
    }

    private static void StartsWithoutDataAndKeepsAnEmptyFile()
    {
        using var storage = new TestDirectory();
        storage.OpenConfig().Bind("Bookmarks", "Entries", "").Value = "0:item%3Astale-config";
        var window = Open(storage, storage.OpenConfig());
        Check(!Directory.Exists(storage.Patterns) && Snapshot(window) == new BookmarkBook().Serialize(),
            "Old config is ignored and a clean startup does not create a data directory.");
        Toggle(window, "item:temporary");
        Toggle(window, "item:temporary");
        File.WriteAllText(storage.LegacyText, "nei3|P:0:0|E:0::item%3Astale:1:0:::");
        Check(((JArray)JObject.Parse(File.ReadAllText(storage.Bookmarks))["entries"]!).Count == 0 &&
            Snapshot(Open(storage, storage.OpenConfig())) == Snapshot(window),
            "Removing the final bookmark persists an authoritative empty JSON book, overriding stale text entries.");
    }

    private static void FailedMigrationPreservesTextFile()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        const string payload = "nei3|P:0:0|G:0:group:0|E:0:group:item%3Alegacy:4:4:::";
        const string damaged = payload + "|broken";
        File.WriteAllText(storage.LegacyText, damaged);
        var window = Open(storage, storage.OpenConfig());
        Toggle(window, "item:new");
        Check(!File.Exists(storage.Bookmarks) && File.ReadAllText(storage.LegacyText) == damaged,
            "A failed conversion leaves the old data intact without creating a partial JSON file.");
        File.WriteAllText(storage.LegacyText, payload);
        var expected = new BookmarkBook();
        expected.Load(payload);
        Check(Snapshot(Open(storage, storage.OpenConfig())) == expected.Serialize() && File.Exists(storage.Bookmarks),
            "A later startup can migrate the text file after it is repaired.");
    }

    private static void DamagedFileIsNotOverwritten()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        const string text = "nei3|P:0:0|E:0::item%3Abackup:1:0:::";
        File.WriteAllText(storage.LegacyText, text);
        foreach (string invalid in new[] { "{", "{\"format\":99}", "{\"format\":1,\"format\":1}",
            new BookmarkBook().ToJson().Replace("\"pages\": []", "\"pages\": [false]") })
        {
            File.WriteAllText(storage.Bookmarks, invalid);
            var window = Open(storage, storage.OpenConfig());
            Check(Snapshot(window) == new BookmarkBook().Serialize(), "Invalid JSON must not fall back to the old text file.");
            Toggle(window, "item:new");
            Check(File.ReadAllText(storage.Bookmarks) == invalid && File.ReadAllText(storage.LegacyText) == text,
                "Invalid active JSON and the old text file must not be overwritten.");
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
