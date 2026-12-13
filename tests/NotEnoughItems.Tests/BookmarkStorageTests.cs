using System.Reflection;
using BepInEx.Configuration;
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
        FailedMigrationPreservesLegacy();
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
        original.Add("独立页", "item:missing", 7, "lot", showQuantity: true);
        original.Add("独立页", "recipe/demo/press", 3, "lot", showRecipe: true, productId: "item:panel");
        original.ToggleCollapsed("独立页", "lot");
        original.SetFavoriteRoute("item:panel", "recipe/demo/press");
        original.UpdateSavedItems(id => id == "item:missing" ? new BookmarkBook.ItemSnapshot("旧物品", "旧模组") : null);
        string payload = original.Serialize();
        var config = storage.OpenConfig();
        config.Bind("NotEnoughItems", "HistoryStrip", true).Value = false;
        SetLegacy(config, payload);

        var window = Open(storage, storage.OpenConfig());
        Check(Snapshot(window) == payload && File.ReadAllText(storage.Bookmarks) == payload,
            "Migration preserves the full serialized book, including order, groups, quantities, snapshots and favorites.");
        Check(!File.ReadAllText(storage.ConfigPath).Contains("Entries =") &&
            !storage.OpenConfig().Bind("NotEnoughItems", "HistoryStrip", true).Value, "Only the old bookmark entry is removed from config.");
        Toggle(window, "item:new");
        Check(Snapshot(Open(storage, storage.OpenConfig())) == Snapshot(window) && File.ReadAllText(patterns) == emptyPatterns,
            "A new window loads the independent book without touching the pattern library.");
    }

    private static void StartsWithoutDataAndKeepsAnEmptyFile()
    {
        using var storage = new TestDirectory();
        var window = Open(storage, storage.OpenConfig(autosave: false));
        Check(!Directory.Exists(storage.Patterns), "A clean startup does not create a data directory.");
        Toggle(window, "item:temporary");
        Toggle(window, "item:temporary");
        SetLegacy(storage.OpenConfig(), "0:item%3Astale");
        Check(File.Exists(storage.Bookmarks) && Snapshot(Open(storage, storage.OpenConfig())) == Snapshot(window),
            "Removing the final bookmark still persists an authoritative empty book, overriding stale config entries.");
    }

    private static void FailedMigrationPreservesLegacy()
    {
        using var storage = new TestDirectory();
        const string payload = "nei2|0:group:item%3Alegacy:4";
        SetLegacy(storage.OpenConfig(), payload);
        File.WriteAllText(storage.Patterns, "not a directory");
        var window = Open(storage, storage.OpenConfig());
        var expected = new BookmarkBook();
        expected.Load(payload);
        Check(Snapshot(window) == expected.Serialize() && File.ReadAllText(storage.ConfigPath).Contains(payload),
            "A failed write leaves old config and in-memory bookmarks available.");
        File.Delete(storage.Patterns);
        Check(Snapshot(Open(storage, storage.OpenConfig())) == expected.Serialize() && File.Exists(storage.Bookmarks),
            "A later startup can migrate the legacy records when the path is repaired.");
    }

    private static void DamagedFileIsNotOverwritten()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        const string corrupt = "nei3|P:0:0|broken";
        File.WriteAllText(storage.Bookmarks, corrupt);
        SetLegacy(storage.OpenConfig(), "0:item%3Abackup");
        var window = Open(storage, storage.OpenConfig());
        Toggle(window, "item:new");
        Check(File.ReadAllText(storage.Bookmarks) == corrupt && File.ReadAllText(storage.ConfigPath).Contains("item%3Abackup"),
            "An invalid active file must not be overwritten or trigger stale config migration and cleanup.");
    }

    private static void SetLegacy(ConfigFile config, string data) => config.Bind("Bookmarks", "Entries", "").Value = data;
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
        internal string Bookmarks => Path.Combine(Patterns, "bookmarks.txt");
        internal string ConfigPath => Path.Combine(_root.FullName, "nei.cfg");
        internal ConfigFile OpenConfig(bool autosave = true) => new(ConfigPath, saveOnInit: false) { SaveOnConfigSet = autosave };
        public void Dispose() => _root.Delete(recursive: true);
    }
}
