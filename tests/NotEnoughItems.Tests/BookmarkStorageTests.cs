using System.Reflection;
using BepInEx.Configuration;
using CUCoreLib.Data;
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
        ResolvesNamesFromLiveCatalog();
        FailedMigrationPreservesConfig();
        DamagedFileIsNotOverwritten();
        RemembersPositionAndReloadsFromDisk();
        FavoritesFileIsIndependentAndRecoverable();
        MigratesLegacyFavoritesOnce();
        MigratesLegacyFavoritesDirectory();
    }

    private static void MigratesLegacyFavoritesDirectory()
    {
        using (var storage = new TestDirectory())
        {
            Directory.CreateDirectory(storage.LegacyPatterns);
            string oldFavorites = Path.Combine(storage.LegacyPatterns, "favorites.json");
            string oldBookmarks = Path.Combine(storage.LegacyPatterns, "bookmarks.json");
            File.WriteAllText(oldFavorites, "{\"format\":1,\"items\":[\"item:from-patterns\"]}");
            File.WriteAllText(oldBookmarks, """
                {"format":3,"pages":[{"name":"0","display":{}}],
                 "entries":[{"page":"0","id":"item:book","quantity":1}],
                 "favorites":["item:old","recipe/demo/press"],
                 "favoriteRoutes":{"item:panel":"recipe/demo/press"}}
                """);
            var window = Open(storage, storage.OpenConfig());
            string data = storage.Patterns;
            var bookmarks = JObject.Parse(File.ReadAllText(Path.Combine(data, "bookmarks.json")));
            Check(BookmarkBook.FavoritesFromJson(File.ReadAllText(Path.Combine(data, "favorites.json"))).SequenceEqual(["item:from-patterns"]),
                "The old Patterns favorites file migrates to Data/favorites.json.");
            Check((int?)bookmarks["format"] == 4 && bookmarks["favorites"] == null &&
                (string?)bookmarks["preferredRoutes"]?["item:panel"] == "recipe/demo/press",
                "The old Patterns bookmarks migrate to format 4 with internal preferred routes.");
            Check(Snapshot(window).Contains("|F:item%3Afrom-patterns"), "The migrated window exposes the item favorites.");
            Check(!File.Exists(oldFavorites) && !File.Exists(oldBookmarks),
                "The old Patterns favorites and bookmarks files are removed from their former location. " +
                $"favorites={File.Exists(oldFavorites)} bookmarks={File.Exists(oldBookmarks)} " +
                $"files=[{string.Join(",", Directory.EnumerateFiles(storage.LegacyPatterns, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(storage.LegacyPatterns, path)))}]");
            Check(File.Exists(Path.Combine(storage.LegacyPatterns, "legacy-data", "favorites.json")) &&
                File.Exists(Path.Combine(storage.LegacyPatterns, "legacy-data", "bookmarks.json")),
                "The migrated favorites and bookmarks originals are archived under Patterns/legacy-data.");
        }
        using (var storage = new TestDirectory())
        {
            Directory.CreateDirectory(storage.LegacyPatterns);
            string oldBookmarks = Path.Combine(storage.LegacyPatterns, "bookmarks.json");
            File.WriteAllText(oldBookmarks, """
                {"format":3,"pages":[{"name":"0","display":{}}],"entries":[],
                 "favorites":["item:legacy-only","recipe/demo/press"],"favoriteRoutes":{}}
                """);
            Open(storage, storage.OpenConfig());
            Check(BookmarkBook.FavoritesFromJson(File.ReadAllText(storage.Favorites)).SequenceEqual(["item:legacy-only"]) &&
                !File.Exists(oldBookmarks) && !File.Exists(Path.Combine(storage.LegacyPatterns, "favorites.json")),
                "Legacy item favorites from Patterns/bookmarks.json migrate into Data/favorites.json when no favorites file exists.");
        }
    }

    private static void FavoritesFileIsIndependentAndRecoverable()
    {
        using var storage = new TestDirectory();
        object window = Open(storage, storage.OpenConfig());
        FieldInfo Field(string name) => Window.GetField(name, Instance)!;
        object Book() => Field("_book").GetValue(window)!;
        object? Call(string name, params object?[] args) => Window.GetMethod(name, Instance)!.Invoke(window, args);
        bool FavoritesBlocked() => (bool)Field("_bookmarkStorage").FieldType.GetProperty("FavoritesSavingBlocked", Instance)!.GetValue(Field("_bookmarkStorage").GetValue(window))!;
        string Favorites() => string.Join(",", ((IEnumerable<string>)Book().GetType().GetProperty("FavoriteMaterials", Instance)!.GetValue(Book())!)
            .OrderBy(id => id, StringComparer.Ordinal));
        void ToggleFavorite(string id)
        {
            var book = Book();
            Check((bool)book.GetType().GetMethod("ToggleFavoriteMaterial", Instance)!.Invoke(book, [id])!, "Toggle the item favorite.");
            Call("SaveBookmarks");
        }

        ToggleFavorite("item:apple");
        Check(File.Exists(storage.Favorites) && !File.Exists(storage.Bookmarks) &&
            BookmarkBook.FavoritesFromJson(File.ReadAllText(storage.Favorites)).SequenceEqual(["item:apple"]) &&
            File.ReadAllText(storage.Favorites).ReplaceLineEndings("\n") == "{\n  \"format\": 1,\n  \"items\": [\n    \"item:apple\"\n  ]\n}\n",
            "Saving the first item favorite creates only favorites.json in the documented item-only format.");
        string favorites = File.ReadAllText(storage.Favorites);
        Call("ToggleBookmark", "item:book", 1);
        Check(File.Exists(storage.Bookmarks) && File.ReadAllText(storage.Favorites) == favorites,
            "Saving a bookmark does not rewrite favorites.json.");
        File.AppendAllText(storage.Bookmarks, "\n\n");
        string bookmarks = File.ReadAllText(storage.Bookmarks);
        Check((bool)Call("ReloadBookmarks")!, "Reload externally formatted bookmarks and favorites.");
        ToggleFavorite("item:pear");
        Check(File.ReadAllText(storage.Bookmarks) == bookmarks &&
            BookmarkBook.FavoritesFromJson(File.ReadAllText(storage.Favorites)).SequenceEqual(["item:apple", "item:pear"]),
            "Saving a favorite never rewrites bookmarks.json, even after loading an externally formatted file.");

        File.WriteAllText(storage.Favorites, "{");
        Check((bool)Call("ReloadBookmarks")! && Favorites() == "item:apple,item:pear" && FavoritesBlocked(),
            "Reloading bookmarks with a damaged favorites file keeps the current favorites and pauses favorite writes.");
        ToggleFavorite("item:tmp");
        Check(File.ReadAllText(storage.Favorites) == "{", "A damaged favorites file is never overwritten.");
        File.WriteAllText(storage.Favorites, "{\"format\":1,\"items\":[\"item:apple\",\"item:pear\"]}");
        Check((bool)Call("ReloadFavorites")! && !FavoritesBlocked() && Favorites() == "item:apple,item:pear",
            "Reloading favorites recovers the repaired favorites and re-enables saving.");
        File.Delete(storage.Favorites);
        Check(!(bool)Call("ReloadFavorites")! && FavoritesBlocked() && Favorites() == "item:apple,item:pear",
            "A missing favorites file keeps the current favorites and pauses favorite writes.");
        Check((bool)Call("ReloadBookmarks")! && FavoritesBlocked() && Favorites() == "item:apple,item:pear",
            "A full bookmark reload also preserves current favorites when favorites.json is missing.");
        ToggleFavorite("item:kiwi");
        Check(!File.Exists(storage.Favorites), "A missing favorites file is not recreated while favorite writes are paused.");
        File.WriteAllText(storage.Favorites, "{\"format\":1,\"items\":[\"item:apple\",\"item:pear\"]}");
        Check((bool)Call("ReloadFavorites")! && !FavoritesBlocked() && Favorites() == "item:apple,item:pear",
            "Restoring and reloading favorites resumes saving.");

        File.WriteAllText(storage.Favorites, "{\"format\":1,\"items\":[\"recipe/demo/press\"]}");
        window = Open(storage, storage.OpenConfig());
        Check(FavoritesBlocked() && Favorites() == "" && File.ReadAllText(storage.Favorites).Contains("recipe/demo/press"),
            "A favorites file containing a recipe is invalid, kept intact and blocks favorite writes.");
        File.WriteAllText(storage.Favorites, "{\"format\":1,\"items\":[\"item:apple\"]}");
        Check((bool)Call("ReloadFavorites")! && !FavoritesBlocked() && Favorites() == "item:apple",
            "The debug reload recovers favorites after a startup load failed.");
    }

    private static void MigratesLegacyFavoritesOnce()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        const string legacy = """
            {"format":3,"pages":[{"name":"0","display":{}}],
             "entries":[{"page":"0","id":"item:book","quantity":1}],
             "favorites":["item:fav","recipe/demo/press"],
             "favoriteRoutes":{"item:panel":"recipe/demo/press"}}
            """;
        File.WriteAllText(storage.Bookmarks, legacy);
        Open(storage, storage.OpenConfig());
        var saved = JObject.Parse(File.ReadAllText(storage.Bookmarks));
        Check(BookmarkBook.FavoritesFromJson(File.ReadAllText(storage.Favorites)).SequenceEqual(["item:fav"]) &&
            (int?)saved["format"] == 4 && saved["favorites"] == null && saved["favoriteRoutes"] == null &&
            (string?)saved["preferredRoutes"]?["item:panel"] == "recipe/demo/press" &&
            BookmarkBook.FromJson(File.ReadAllText(storage.Bookmarks)).Entries.Any(entry => entry.Id == "item:book"),
            "Legacy material favorites migrate to favorites.json; recipe favorites are dropped and routes become internal preferred routes.");
        string migrated = File.ReadAllText(storage.Bookmarks);
        File.WriteAllText(storage.Favorites, "{\"format\":1,\"items\":[\"item:existing\"]}");
        File.WriteAllText(storage.Bookmarks, legacy);
        Open(storage, storage.OpenConfig());
        Check(BookmarkBook.FavoritesFromJson(File.ReadAllText(storage.Favorites)).SequenceEqual(["item:existing"]) &&
            File.ReadAllText(storage.Bookmarks) == migrated,
            "An existing favorites.json is authoritative; repeated legacy bookmarks are upgraded without re-importing favorites.");

        using var recipesOnly = new TestDirectory();
        Directory.CreateDirectory(recipesOnly.Patterns);
        File.WriteAllText(recipesOnly.Bookmarks, """
            {"format":3,"pages":[{"name":"0","display":{}}],"entries":[],
             "favorites":["recipe/demo/press"],"favoriteRoutes":{}}
            """);
        Open(recipesOnly, recipesOnly.OpenConfig());
        var root = JObject.Parse(File.ReadAllText(recipesOnly.Bookmarks));
        Check(!File.Exists(recipesOnly.Favorites) && (int?)root["format"] == 4 && root["favorites"] == null,
            "Recipe-only favorites are dropped without creating an empty favorites file.");

        using var blocked = new TestDirectory();
        Directory.CreateDirectory(blocked.Patterns);
        File.WriteAllText(blocked.Bookmarks, legacy);
        File.WriteAllText(blocked.Favorites, "{");
        Open(blocked, blocked.OpenConfig());
        Check(File.ReadAllText(blocked.Bookmarks) == legacy && File.ReadAllText(blocked.Favorites) == "{",
            "A damaged favorites file leaves legacy favorites fields retryable instead of rewriting bookmarks.json.");
        File.WriteAllText(blocked.Favorites, "{\"format\":1,\"items\":[\"item:kept\"]}");
        Open(blocked, blocked.OpenConfig());
        var repaired = JObject.Parse(File.ReadAllText(blocked.Bookmarks));
        Check((int?)repaired["format"] == 4 && repaired["favorites"] == null &&
            BookmarkBook.FavoritesFromJson(File.ReadAllText(blocked.Favorites)).SequenceEqual(["item:kept"]),
            "After favorites.json is repaired, the next startup completes the one-time migration.");
    }

    private static void RemembersPositionAndReloadsFromDisk()
    {
        using var storage = new TestDirectory();
        object Reopen() => Open(storage, storage.OpenConfig());
        object window = Reopen();
        object? Call(string name, params object[] args) => Window.GetMethod(name, Instance)!.Invoke(window, args);
        bool Reload() => (bool)Call("ReloadBookmarks")!;
        FieldInfo Field(string name) => Window.GetField(name, Instance)!;
        bool At(string page, int screen) => Equals(Field("_group").GetValue(window), page) &&
            Equals(Field("_bookmarkPage").GetValue(window), screen);

        Check(!Reload(), "Reload without a file should not create a book or migrate old config.");
        Toggle(window, "item:first");
        Check(File.Exists(storage.Bookmarks), "A missing file must not block the first save.");
        const string page = "备料 = 2";
        var book = new BookmarkBook();
        for (int i = 0; i < 60; i++) book.Add(page, $"item:part{i}", 1);
        storage.WriteBook(book);
        Check(Reload(), "Load externally added pages.");
        Call("ChangeBookmarkPage", 1);
        Call("SetBookmarkScreen", 2);
        window = Reopen();
        Check(At(page, 2), "A new window restores the named page and its screen without any bookmark edits.");

        book.ToggleFavoriteMaterial("item:part1");
        book.Add(page, "item:external", 4);
        string external = book.ToJson() + "\n";
        File.WriteAllText(storage.Bookmarks, external);
        File.WriteAllText(storage.Favorites, book.FavoritesToJson());
        Call("SetBookmarkScreen", 1);
        Field("_confirmBookmarkPageDelete").SetValue(window, true);
        Check(Reload() && Snapshot(window) == book.Serialize() && At(page, 1) &&
            Equals(Field("_confirmBookmarkPageDelete").GetValue(window), false) && File.ReadAllText(storage.Bookmarks) == external,
            "Navigating and reloading must not overwrite external changes or carry a delete confirmation across books.");

        File.WriteAllText(storage.Bookmarks, "{");
        Check(!Reload() && Snapshot(window) == book.Serialize() && At(page, 1), "A bad edit leaves the active book and page intact.");
        Toggle(window, "item:temporary");
        Check(File.ReadAllText(storage.Bookmarks) == "{", "Do not overwrite a damaged file after reload fails.");
        storage.WriteBook(book);
        Check(Reload() && At(page, 1), "Repair and reload without restarting.");
        Toggle(window, "item:new");
        Check(BookmarkBook.FromJson(File.ReadAllText(storage.Bookmarks)).Page(page).Any(e => e.Id == "item:new"),
            "Saving resumes on the selected page after a successful reload.");
        storage.WriteBook(new BookmarkBook());
        Check(Reload() && At(BookmarkBook.DefaultPage, 0), "A deleted page falls back to the start of the default page.");
        storage.WriteBook(book);
        window = Reopen();
        Check(At(BookmarkBook.DefaultPage, 0), "The fallback replaces the stale selection even if its name reappears.");
    }

    internal static void ItemDataIsPerBookmarkAndReversible()
    {
        const string id = "item:flask";
        var source = JObject.Parse("""
            {"id":"flask","condition":0.625,"favourited":true,"label":"药|水:50%","swatch":3,"wetTime":-1000,
             "decayMultiplier":1,"nameAppend":null,"components":{"WaterContainerItem:0":{"stack":[{"liquidId":"water","amount":100}]}},
             "providers":{"demo":{"version":3,"payload":{"note":"2026-10-01T12:00:00Z"}}},"contents":[]}
            """);
        BookmarkItemData Read() => BookmarkItemData.Parse(id, source.ToString());
        var a = Read();
        var reordered = new JObject(source.Properties().Reverse());
        Check(a == BookmarkItemData.Parse(id, reordered.ToString()), "Object key order is not item identity.");
        source["components"]!["WaterContainerItem:0"]!["stack"]![0]!["amount"] = 99;
        var b = Read();
        source["contents"] = new JArray(b.Open());
        var c = Read();
        Check(a != b && b != c && (int)a.Open()["components"]!["WaterContainerItem:0"]!["stack"]![0]!["amount"]! == 100,
            "Snapshot identity includes components and nested items, with no live references.");
        var book = new BookmarkBook();
        foreach (var data in new[] { a, b, c }) Check(book.Toggle("0", id, 1, "", data: data), "Bookmark each variant.");
        Check(book.Entries.Count == 3 && book.Toggle("0", id, 9, "", data: b) && book.Entries.Count == 2 &&
            book.Entries[0].ItemData == a && book.Entries[1].ItemData == c, "Toggle removes only the exact snapshot, regardless of requested count.");
        Check(book.Toggle("0", id, 1) && book.Entries.Count == 3 && book.Toggle("0", id, 1, "") && book.Entries.Count == 2,
            "Plain and disabled toggles cannot erase a saved variant.");
        Check(!book.Toggle("0", "item:other", 1, "", data: a), "Do not attach a snapshot to another item.");
        book.SetQuantity(book.Entries[0], 7);
        book.GroupRange(book.Entries[0], book.Entries[1]);
        var copy = new BookmarkBook();
        Check(copy.Import(book.CopyGroup("0", book.Entries[0].Group), "new") && copy.Entries[0].ItemData == a &&
            copy.Entries[1].ItemData == c && copy.Entries[0].Quantity == 7, "Copied groups must preserve variant data and quantity.");
        string before = copy.Serialize();
        Check(!copy.Import(book.CopyEntry(book.Entries[0]).Replace("item%3Aflask", "item%3Aother")) &&
            !copy.Import(book.CopyEntry(book.Entries[1]) + "!") && copy.Serialize() == before,
            "Reject mismatched or damaged clipboard data atomically.");

        using var storage = new TestDirectory();
        var legacy = JObject.Parse(book.ToJson());
        legacy["format"] = 2;
        legacy.Remove("preferredRoutes");
        legacy["favorites"] = new JArray();
        legacy["favoriteRoutes"] = new JObject();
        legacy["savedItems"] = new JObject { [id] = new JObject { ["name"] = "Old flask", ["source"] = "Old mod" } };
        var group = legacy["entries"]![0]!["group"]!;
        group[0]!["itemData"] = a.Json;
        group[1]!["itemData"] = c.Json;
        Directory.CreateDirectory(storage.Patterns);
        File.WriteAllText(storage.Bookmarks, legacy.ToString());
        var config = storage.OpenConfig();
        var window = Open(storage, config);
        string migrated = File.ReadAllText(storage.Bookmarks);
        var root = JObject.Parse(migrated);
        var members = root["entries"]![0]!["group"]!;
        Check(root["savedItems"] == null && !migrated.Contains("Old flask") && !migrated.Contains("Old mod") &&
            migrated.ReplaceLineEndings("\n").Contains("\"itemData\": {\n") && members[0]!["itemData"] is JObject &&
            (int?)members[1]!["itemData"]!["contents"]![0]!["components"]!["WaterContainerItem:0"]!["stack"]![0]!["amount"] == 99 &&
            BookmarkBook.FromJson(migrated, out bool upgrade).Serialize() == book.Serialize() && !upgrade,
            "Upgrade nested snapshots in place once, without a name cache, escaped JSON or changes to item state.");
        var setting = config.Bind("NotEnoughItems", "SaveBookmarkItemData", true);
        object? Active()
        {
            object instance = Window.GetField("_book", Instance)!.GetValue(window)!;
            var rows = (System.Collections.IList)instance.GetType().GetField("Entries", Instance)!.GetValue(instance)!;
            return Window.GetMethod("ActiveBookmarkData", Instance)!.Invoke(window, [rows[0]]);
        }
        Check(!setting.Value && Active() == null, "Existing installations default to plain bookmarks.");
        Toggle(window, id);
        setting.Value = true;
        window = Open(storage, storage.OpenConfig());
        Check(Active() != null, "Enabling after saving and reopening brings the original snapshot back.");
        var reloaded = BookmarkBook.FromJson(File.ReadAllText(storage.Bookmarks));
        Check(reloaded.Entries.Count == 3 && reloaded.Entries[0].ActiveData(true) == a && reloaded.Entries[1].ItemData == c &&
            reloaded.Entries[2].ItemData == null, "The disabled save kept both variants and added a plain row.");
        reloaded.Remove(reloaded.Entries[1]);
        Check(BookmarkBook.FromJson(reloaded.ToJson()).Entries.Select(e => e.ItemData).SequenceEqual([a, null]),
            "Only deleting an entry discards its own data.");

        var deep = a.Open();
        for (int i = 0; i < BookmarkItemData.MaxNesting; i++)
        {
            var outer = a.Open();
            outer["contents"] = new JArray(deep);
            deep = outer;
        }
        var nested = BookmarkItemData.Parse(id, deep.ToString(Newtonsoft.Json.Formatting.None));
        book.Entries[0].ItemData = nested;
        Check(BookmarkBook.FromJson(book.ToJson()).Entries[0].ItemData == nested,
            "The expanded book must accommodate the full supported container depth plus the surrounding group.");
        members[0]!["itemData"]!["id"] = "wrong";
        string invalid = root.ToString();
        File.WriteAllText(storage.Bookmarks, invalid);
        Toggle(Open(storage, storage.OpenConfig()), "item:new");
        Check(File.ReadAllText(storage.Bookmarks) == invalid, "A mismatched expanded snapshot must not be overwritten.");
    }

    internal static void ItemFieldsRoundTrip()
    {
        static Item NewItem() => (Item)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Item));
        var item = NewItem();
        item.id = "test"; item.condition = .12345678f; item.favourited = true; item.label = "label"; item.colorSwatch = 4;
        item.wetTime = 7.5f; item.nameAppend = "suffix"; item.decayMultiplier = .75f;
        var state = Window.Assembly.GetType("NotEnoughItems.BookmarkItemState", true)!;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var serializer = (Newtonsoft.Json.JsonSerializer)state.GetMethod("Serializer", flags)!.Invoke(null, null)!;
        var ammo = (AmmoScript)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(AmmoScript));
        var bottle = (WaterContainerItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(WaterContainerItem));
        ammo.rounds = 3; ammo.maxRounds = 15;
        bottle.stack = [new LiquidStack("water", 12.5f)];
        var components = new JObject { ["AmmoScript:0"] = JObject.FromObject(ammo, serializer),
            ["WaterContainerItem:0"] = JObject.FromObject(bottle, serializer) };
        var fields = (JObject)state.GetMethod("CaptureFields", flags)!.Invoke(null, [item, components, new JObject(), new JArray()])!;
        var data = BookmarkItemData.Parse("item:test", fields.ToString());
        var preview = data.ReadPreview();
        Check(preview is { Label: "label", Suffix: "suffix", Rounds: "3/15" } &&
            preview.Slots.Single().Quantity?.FullText == "12.5mL", "Read the actual game serializer's ammo and liquid fields.");
        var restored = NewItem();
        restored.id = item.id;
        state.GetMethod("RestoreFields", flags)!.Invoke(null, [restored, data.Open()]);
        Check(restored.condition == item.condition && restored.favourited && restored.label == item.label && restored.colorSwatch == 4 &&
            restored.wetTime == item.wetTime && restored.nameAppend == item.nameAppend && restored.decayMultiplier == item.decayMultiplier,
            "Snapshot round trip preserves native item state rather than resetting to full condition.");
        ammo.rounds = 15;
        bottle.stack[0].amount = 40f;
        var saved = data.Open()["components"]!;
        using var ammoReader = saved["AmmoScript:0"]!.CreateReader();
        using var bottleReader = saved["WaterContainerItem:0"]!.CreateReader();
        serializer.Populate(ammoReader, ammo);
        serializer.Populate(bottleReader, bottle);
        Check(ammo.rounds == 3 && ammo.maxRounds == 15 && bottle.stack.Count == 1 && bottle.stack[0].amount == 12.5f,
            "Restoration replaces default liquid stacks and ammo counts, rather than appending or refilling.");
        ContainerLimitsRoundTrip(state, flags, item);
    }

    private static void ContainerLimitsRoundTrip(Type state, BindingFlags flags, Item item)
    {
        var fields = (JObject)state.GetMethod("CaptureFields", flags)!.Invoke(null, [item, new JObject(), new JObject(), new JArray()])!;
        var container = (Container)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Container));
        var capture = state.GetMethod("CaptureContainerLimits", flags)!;
        var restore = state.GetMethod("RestoreContainerLimits", flags)!;
        BookmarkItemData Snapshot() => BookmarkItemData.Parse("item:test", fields.ToString());
        var legacy = Snapshot();
        container.maxWeight = 10.001f;
        container.maxWeightPerItem = 4.001f;
        capture.Invoke(null, [container, fields]);
        Check(Snapshot().ReadPreview() is { IsContainer: true, Slots.Count: 0 }, "An empty container can have a custom limit.");
        var battery = legacy.Open();
        battery["id"] = "battery";
        fields["contents"] = new JArray(battery);
        var upgraded = Snapshot();
        container.maxWeight = 5.001f;
        container.maxWeightPerItem = 2.001f;
        capture.Invoke(null, [container, fields]);
        var book = new BookmarkBook();
        book.Toggle("0", "item:test", 1, "", data: upgraded);
        book.Toggle("0", "item:test", 1, "", data: Snapshot());
        var rows = BookmarkBook.FromJson(book.ToJson()).Entries;
        Check(rows.Count == 2 && rows.All(row => row.ItemData!.ReadPreview().Slots.Single().Id == "item:battery"),
            "Containers with the same contents but different weight limits must remain distinct after reload.");
        restore.Invoke(null, [container, legacy.Open()]);
        Check(container.maxWeight == 5.001f && container.maxWeightPerItem == 2.001f, "Old snapshots keep the prefab limits.");
        restore.Invoke(null, [container, rows[0].ItemData!.Open()]);
        Check(container.maxWeight == 10.001f && container.maxWeightPerItem == 4.001f,
            "Compact and expanded previews use the captured limits without applying the Awake allowance twice.");
        restore.Invoke(null, [container, rows[1].ItemData!.Open()]);
        Check(container.maxWeight == 5.001f && container.maxWeightPerItem == 2.001f, "The second bookmark retains its own limits.");
        fields["container"] = new JObject { ["maxWeight"] = -1, ["maxWeightPerItem"] = "invalid" };
        restore.Invoke(null, [container, Snapshot().Open()]);
        Check(container.maxWeight == 5.001f && container.maxWeightPerItem == 2.001f, "Invalid limits leave preview defaults alone.");
    }

    internal static void EditedSpawnValues()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var state = Window.Assembly.GetType("NotEnoughItems.BookmarkItemState", true)!;
        var apply = state.GetMethod("Apply", flags)!.CreateDelegate<Action<Item, JObject, Func<string, Item>?, Func<string, bool>?>>();
        var start = state.GetMethod("AfterItemStart", flags)!.CreateDelegate<Action<Item>>();
        var bottleStart = state.GetMethod("AfterBottleStart", flags)!.CreateDelegate<Action<Item>>();
        static T New<T>() => (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T));
        var source = New<Item>();
        source.id = "bag";
        source.condition = 1f;
        var fields = (JObject)state.GetMethod("CaptureFields", flags)!.Invoke(null, [source, new JObject(), new JObject(), new JArray()])!;
        var book = new BookmarkBook();
        book.Toggle("0", "item:bag", 1, "", data: BookmarkItemData.FromObject("item:bag", fields));
        var json = JObject.Parse(book.ToJson());
        var edit = json["entries"]![0]!["itemData"]!;
        edit["container"] = new JObject { ["maxWeight"] = 30.5, ["maxWeightPerItem"] = 12 };
        edit["condition"] = .35;
        edit["wetTime"] = 123;
        edit["label"] = "edited";
        var saved = BookmarkBook.FromJson(json.ToString()).Entries.Single().ActiveData(true)!;
        var templateType = state.GetNestedType("SpawnTemplate", BindingFlags.NonPublic)!;
        Func<string, Func<UnityEngine.Vector2, Item>> neverCreate = _ => throw new InvalidOperationException();
        var template = Activator.CreateInstance(templateType, Instance | BindingFlags.Public, null,
            [saved.Open(), neverCreate, null], null)!;
        var restore = templateType.GetMethod("Restore", Instance)!.CreateDelegate<Action<Item, UnityEngine.Vector2>>(template);
        for (int i = 0; i < 137; i++)
        {
            var copy = New<Item>();
            copy.id = "bag";
            var container = New<Container>();
            typeof(Item).GetField("cont", Instance | BindingFlags.Public)!.SetValue(copy, container);
            restore(copy, default);
            Check(copy.condition == .35f && copy.label == "edited" && container.maxWeight == 30.5f,
                "A shared batch template creates independent items and container limits beyond 64 copies.");
            copy.condition = 0;
            copy.label = "changed";
            container.maxWeight = 0;
        }
        foreach (bool? chain in new bool?[] { null, false, true })
        {
            var data = chain == null ? saved : CheatPermission.Decode(
                CheatPermission.Encode([new("bag", 1, false, saved)], chain.Value)!, out _)!.Single().Data!;
            var spawned = New<Item>();
            spawned.id = "bag";
            var bag = New<Container>();
            bag.maxWeight = 5; bag.maxWeightPerItem = 2;
            typeof(Item).GetField("cont", Instance | BindingFlags.Public)!.SetValue(spawned, bag);
            apply(spawned, data.Open(), _ => throw new InvalidOperationException(), chain == null ? null : _ => false);
            Check(bag.maxWeight == 30.5f && bag.maxWeightPerItem == 12 && spawned.condition == .35f && spawned.label == "edited",
                "Apply edited limits and item fields directly to each offline, Together and group spawn.");
            spawned.wetTime = -1000; bag.maxWeight = 5; bag.maxWeightPerItem = 2;
            start(spawned);
            Check(spawned.wetTime == 123 && bag.maxWeight == 30.5f && bag.maxWeightPerItem == 12,
                "Initialization cannot reset wetness or edited limits.");
            spawned.wetTime = 456; bag.maxWeight = 1;
            start(spawned);
            Check(spawned.wetTime == 456 && bag.maxWeight == 1, "Do not pin gameplay state after Start.");
        }

        var bottle = New<Item>();
        bottle.condition = .35f;
        fields["components"]!["WaterContainerItem:0"] = new JObject { ["stack"] = new JArray() };
        state.GetMethod("PrepareSpawn", flags)!.Invoke(null, [bottle, fields]);
        bottle.condition = 0;
        bottleStart(bottle);
        Check(bottle.condition == .35f, "Starting the bottle before Item.Start still restores the saved condition.");
        bottle.condition = .8f;
        start(bottle);
        bottleStart(bottle);
        Check(bottle.condition == .8f, "Later changes to the liquid level must take effect normally.");
    }

    internal static void LegacyContainerPreview(BookmarkItemData saved)
    {
        var book = new BookmarkBook();
        book.Toggle("0", saved.BrowseId, 1, "", data: saved);
        var snapshot = BookmarkBook.FromJson(book.ToJson()).Entries.Single().ItemData!.Open();
        var type = Window.Assembly.GetType("NotEnoughItems.BookmarkContainerPreview", true)!;
        var container = (Container)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Container));
        var overrides = new Dictionary<string, ContainerProperties>();
        const string key = "uid:gravbag|#955600";
        var upgrades = new Dictionary<string, int> { [key] = 1, ["uid:other|#955600"] = 3, ["123|gravbag|S:0"] = 5 };
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var restore = Window.Assembly.GetType("NotEnoughItems.BookmarkItemState", true)!.GetMethod("RestoreContainerLimits", flags)!;
        Action Preview(ContainerProperties? custom = null)
        {
            container.maxWeight = 5.001f;
            container.maxWeightPerItem = 4.001f;
            var limits = restore.Invoke(null, [container, snapshot]);
            return (Action)type.GetMethod("BindMissing", flags)!.Invoke(null,
                [container, (string)snapshot["id"]!, (int)snapshot["swatch"]!, limits, custom, overrides, upgrades])!;
        }
        var repaint = Preview();
        repaint();
        Check(FormattableString.Invariant($"{0.4f:0.##}/{container.maxWeight:0.##}u") == "0.4/10u" &&
            Math.Abs(container.maxWeightPerItem - 9.001f) < .00001f && JToken.DeepEquals(snapshot, saved.Open()),
            "An old gravity bag keeps its contents and gains exactly one chip bonus, even across repaints.");
        upgrades[key] = 2;
        repaint();
        Check(Math.Abs(container.maxWeight - 15.001f) < .00001f, "A cached preview sees the updated UID record.");
        upgrades.Remove(key);
        repaint();
        Check(container.maxWeight == 5.001f, "Never borrow an upgrade from another item ID or a former inventory slot.");
        overrides["gravbag"] = new ContainerProperties { Capacity = 10f, MaxWeightPerItem = 6f };
        repaint();
        Check(container.maxWeight == 10.001f && container.maxWeightPerItem == 6.001f, "Use active vanilla overrides once.");
        overrides.Clear();
        upgrades[key] = 1;
        snapshot["container"] = new JObject { ["maxWeight"] = 10.001f };
        Preview();
        Check(container.maxWeight == 10.001f && Math.Abs(container.maxWeightPerItem - 9.001f) < .00001f,
            "A partial snapshot never adds a second bonus to the captured limit.");
        snapshot.Remove("container");
        snapshot["swatch"] = 955601;
        Preview(new ContainerProperties { Capacity = 7, MaxWeightPerItem = 3 });
        Check(container.maxWeight == 7 && container.maxWeightPerItem == 3, "Different UID, exact custom base without vanilla tolerance.");
    }

    private static void LargeContainerInspection(BookmarkItemData full, BookmarkItemData empty)
    {
        var bag = empty.Open();
        bag["id"] = "gravbag";
        bag["components"] = new JObject();
        bag["container"] = new JObject();
        var children = new Dictionary<JObject, List<JObject>>();
        var top = children[bag] = Enumerable.Range(0, BookmarkItemData.MaxItems + 1)
            .Select(_ => empty.Open()).ToList();
        var inner = bag;
        for (int i = 0; i <= BookmarkItemData.MaxNesting; i++)
        {
            var next = (JObject)bag.DeepClone();
            children[inner].Add(next);
            children[next] = [];
            inner = next;
        }
        children[inner].AddRange([full.Open(), empty.Open(), bag]); // A stray back-reference must not loop.
        var inspected = BookmarkItemData.Inspect(bag, node => node, node => children[node]);
        var saved = (JObject)bag.DeepClone();
        saved["contents"] = new JArray(top);
        try
        {
            BookmarkItemData.FromObject("item:gravbag", saved);
            throw new Exception("A large inspection must not raise the bookmark limit.");
        }
        catch (InvalidDataException) { }

        children[inner][0]["label"] = "changed";
        top.Clear();
        var slots = inspected.ReadPreview().Slots;
        Check(slots.Count == BookmarkItemData.MaxItems + 2 && slots[0].Data == empty && slots[^1].Id == "item:gravbag",
            "U keeps every direct item, including duplicates and items past the bookmark limit.");
        var grid = ContainerSlot.Merge(slots);
        Check(grid.Count == 2 && grid[0].Quantity?.Value == BookmarkItemData.MaxItems + 1 &&
            ReferenceEquals(grid[0].Data, slots[0].Data) && grid[1].Data == slots[^1].Data,
            "Merge across page boundaries without truncating the count or replacing the first snapshot.");
        var tooltip = (JArray)inspected.OpenForTooltip()["contents"]!;
        Check(tooltip.Count == slots.Count && tooltip.Last!["contents"] is JArray { Count: 0 },
            "The native tooltip receives just the direct items, not the whole tree.");
        for (int i = 0; i <= BookmarkItemData.MaxNesting; i++) slots = slots[^1].Data!.ReadPreview().Slots;
        Check(slots.Count == 2 && slots[0].Data == full && slots[1].Data == empty &&
            slots[0].Data!.ReadPreview().Slots.Single().Quantity?.FullText == "12.5mL" &&
            slots[1].Data!.ReadPreview() is { IsContainer: true, Slots.Count: 0 },
            "Deeply nested flasks keep their own captured labels, liquid quantities and explicit emptiness.");

        ContainerSlot Nested(BookmarkItemData flask)
        {
            var root = (JObject)bag.DeepClone();
            var parent = root;
            for (int i = 0; i <= BookmarkItemData.MaxNesting; i++)
            {
                var child = (JObject)bag.DeepClone();
                children[parent] = [child];
                parent = child;
            }
            children[parent] = [flask.Open()];
            var data = BookmarkItemData.Inspect(root, node => node, node => children[node]);
            return new ContainerSlot(data.BrowseId, data);
        }
        var first = Nested(full);
        var other = Nested(empty);
        var bags = ContainerSlot.Merge([first, other, Nested(full)]);
        Check(first.Data!.Json == other.Data!.Json && bags.Count == 2 && bags[0].Quantity?.Value == 2 &&
            ReferenceEquals(bags[0].Data, first.Data) && ReferenceEquals(bags[1].Data, other.Data),
            "Equal live bags merge by their entire contents, not just the shell or the child list reference.");
    }

    internal static void ContainerLookup()
    {
        const string id = "item:flask";
        var root = JObject.Parse("""
            {"id":"flask","condition":0.5,"favourited":false,"label":"blue","swatch":1,"wetTime":-1000,
             "decayMultiplier":1,"nameAppend":null,"components":{"WaterContainerItem:0":{"stack":[{"liquidId":"water","amount":12.5},
             {"liquidId":"water","amount":0},{"liquidId":"","amount":30},null]}},"providers":{},"contents":[]}
            """);
        var full = BookmarkItemData.Parse(id, root.ToString());
        root["components"]!["WaterContainerItem:0"]!["stack"] = new JArray();
        root["label"] = "empty";
        var empty = BookmarkItemData.Parse(id, root.ToString());
        LargeContainerInspection(full, empty);
        root["components"] = new JObject();
        Check(!BookmarkItemData.Parse(id, root.ToString()).ReadPreview().IsContainer, "A plain snapshot is not a vessel.");
        root["contents"] = new JArray(full.Open(), empty.Open(), full.Open());
        var container = BookmarkItemData.Parse(id, root.ToString());
        var nested = container.ReadPreview();
        Check(nested.Slots.Select(s => s.Data).SequenceEqual([full, empty, full]) &&
            nested.Slots[0].Data!.ReadPreview().Slots.Single().Id == "liquid:water" &&
            empty.ReadPreview() is { IsContainer: true, Slots.Count: 0 }, "Keep nesting, duplicates, order and explicit emptiness.");
        var renamed = full.Open();
        renamed["label"] = "Blue";
        var worn = full.Open();
        worn["condition"] = 0.49;
        var variants = ContainerSlot.Merge([.. nested.Slots, new(id, BookmarkItemData.FromObject(id, renamed)),
            new(id, BookmarkItemData.FromObject(id, worn))]);
        Check(variants.Count == 4 && variants[0].Quantity?.Value == 2 && variants[0].Data == full &&
            variants[1].Data == empty && variants.Skip(1).All(s => s.Quantity == null),
            "An exact repeat merges, but a differently cased label or different condition keeps its own cell.");

        using var storage = new TestDirectory();
        var config = storage.OpenConfig(false);
        var window = Open(storage, config);
        FieldInfo Field(string name) => Window.GetField(name, Instance)!;
        object? Call(string name, params object?[] args) => Window.GetMethod(name, Instance)!.Invoke(window, args);
        var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Field("_plugin").FieldType);
        plugin.GetType().GetField("_language", Instance)!.SetValue(plugin, config.Bind("test", "language", "en-US"));
        Field("_plugin").SetValue(window, plugin);
        var catalog = new Catalog();
        Field("_catalog").SetValue(window, catalog);
        var parse = Field("_lookupData").FieldType.GetMethod("Parse", BindingFlags.NonPublic | BindingFlags.Static)!;
        object SnapshotData(BookmarkItemData data) => parse.Invoke(null, [id, data.Json])!;
        Call("LookupShortcut", id, true, SnapshotData(container));
        Call("GetRecipeMethods");
        Check(Field("_containerSlots").GetValue(window) is System.Collections.ICollection { Count: 2 },
            "The built plugin shows the two distinct flask variants, not the three underlying items.");
        var a = SnapshotData(full);
        var b = SnapshotData(empty);
        CheckPinnedSnapshot(a, b);
        var rect = new UnityEngine.Rect(0, 0, 25, 25);
        object? Hovered() => ((System.Runtime.CompilerServices.ITuple)Call("ItemTargetAt", rect.center)!)[2];
        Call("RegisterItemTarget", rect, id, null, a);
        Check(ReferenceEquals(Hovered(), a) && ((string)Call("SnapshotDetails", a)!).Contains("12.5mL"),
            "The first hover and shortcut must use the full vessel.");
        Call("LookupShortcut", id, true, Hovered());
        Check(Field("_lookupContents").GetValue(window) is string[] contents && contents.SequenceEqual(["liquid:water"]),
            "U on a contained flask includes only its actual liquid in usage results.");
        Check(((Array)Call("GetRecipeMethods")!).Length == 1 && Field("_containerSlots").GetValue(window) is System.Collections.ICollection { Count: 1 },
            "U shows the actual contents even when the container has no other uses.");
        Field("_method").SetValue(window, RecipeMethods.ContainerId);
        var scroll = new UnityEngine.Vector2(0, 42.5f);
        Field("_recipeScroll").SetValue(window, scroll);
        Call("RegisterItemTarget", rect, id, null, b);
        var tip = (string)Call("SnapshotDetails", Hovered())!;
        Check(tip.Contains("empty") && !tip.Contains("12.5mL"), "The same ID and slot must not pin the previous tooltip.");
        Call("LookupShortcut", id, true, Hovered());
        Check(Field("_lookupContents").GetValue(window) is string[] { Length: 0 }, "Empty flasks have no liquid uses.");
        Check(Equals(Field("_recipeScroll").GetValue(window), UnityEngine.Vector2.zero) &&
            ReferenceEquals(Field("_lookupData").GetValue(window), b) && ((Array)Call("GetRecipeMethods")!).Length == 1 &&
            Field("_containerSlots").GetValue(window) is System.Collections.ICollection { Count: 0 },
            "Changing only the snapshot opens an empty grid without stale contents.");
        Call("LookupShortcut", id, false, b);
        Check(((Array)Call("GetRecipeMethods")!).Length == 0 && Field("_lookupData").GetValue(window) == null &&
            Field("_containerSlots").GetValue(window) == null, "R must not retain or show the container view.");
        Call("Back");
        Check(ReferenceEquals(Field("_lookupData").GetValue(window), b) && ((Array)Call("GetRecipeMethods")!).Length == 1,
            "Returning from R restores the empty vessel's U tab.");
        Call("Back");
        Check(ReferenceEquals(Field("_lookupData").GetValue(window), a) && Equals(Field("_recipeScroll").GetValue(window), scroll) &&
            Equals(Field("_method").GetValue(window), RecipeMethods.ContainerId), "Return to the original snapshot, tab and grid position.");
        var tab = ((Array)Call("GetRecipeMethods")!).GetValue(0)!;
        Check(Equals(tab.GetType().GetProperty(nameof(RecipeMethod.TabIconItemId), Instance)!.GetValue(tab), "gravbag"),
            "The restored container tab should use the gravity bag item icon.");

        // CUCoreLib derives every custom item from LiquidItemInfo, even ordinary tools.
        var tool = new CatalogItem("test-tool", nativeItemInfo: new CustomItemInfo());
        var bag = new CatalogItem("test-bag", nativeItemInfo: new CustomItemInfo { Container = new ContainerProperties() });
        var bottle = new CatalogItem("test-bottle", nativeItemInfo: new CustomItemInfo { capacity = 250f });
        var drink = new CatalogItem("test-drink", nativeItemInfo: new LiquidItemInfo
            { capacity = 500f, defaultContents = [new LiquidStack("water", 125f)] });
        (CatalogItem Item, int? Slots)[] cases = [(tool, null), (bag, 0), (bottle, 0), (drink, 1)];
        foreach (var (item, _) in cases) catalog.RegisterItem(item);
        catalog.RegisterRecipe(new NotEnoughItems.Recipe("pack", "test", cases.Select(c => new RecipeIngredient(c.Item.Id)).ToArray(),
            [new RecipeOutput("parcel")]));
        bool Results(int methods, int? slots) => ((Array)Call("GetRecipeMethods")!).Length == methods &&
            (Field("_containerSlots").GetValue(window) as System.Collections.ICollection)?.Count == slots;
        foreach (var (item, slots) in cases)
        {
            int methods = slots.HasValue ? 2 : 1;
            Call("LookupShortcut", item.BrowseId, true, null);
            Check(Results(methods, slots), $"U must distinguish a real container from a plain item: {item.Id}.");
            Call("Lookup", item.BrowseId, true);
            Check(Results(1, null), $"Right-click must keep only ordinary uses for {item.Id}.");
            Call("Back");
            Check(Results(methods, slots), $"Back must restore the shortcut lookup for {item.Id}.");
            Call("LookupShortcut", item.BrowseId, false, null);
            Check(Results(0, null), $"R must not show contents for {item.Id}.");
        }
    }

    private static void CheckPinnedSnapshot(object full, object empty)
    {
        var type = Window.Assembly.GetType("NotEnoughItems.NativeTooltip+Content", true)!;
        var refresh = type.GetMethod("RefreshPinned", Instance)!;
        object Tip(object? data, string description, bool native, bool expanded = true, string? note = null) =>
            Activator.CreateInstance(type, ["Flask", description, note, null, null, null, null, null, data, expanded, native, false])!;
        object Repaint(object previous, object current) => refresh.Invoke(previous, [current])!;
        string? Read(object tip, string name) => (string?)type.GetProperty(name, Instance)!.GetValue(tip);

        var pinned = Tip(full, "water 12.5mL", true);
        var fallback = Tip(full, "catalog", false, note: "new hint");
        for (int i = 0; i < 300; i++) pinned = Repaint(pinned, fallback);
        Check(Read(pinned, "Description") == "water 12.5mL" && Read(pinned, "Note") == "new hint",
            "A long Shift hover keeps the last native description even with IDs hidden, without freezing hints.");
        foreach (var next in new[] { Tip(empty, "empty", false), Tip(null, "plain", false),
            Tip(full, "compact", false, expanded: false), Tip(full, "updated", true) })
            Check(Read(Repaint(pinned, next), "Description") == Read(next, "Description"),
                "Changing snapshots, expansion, or receiving a valid update must refresh a pinned item in place.");
    }

    private static void CheckLocalDirectory()
    {
        var library = typeof(Catalog).Assembly.GetType("NotEnoughItems.RecipePatternLibrary", true)!;
        string directory = (string)library.GetProperty("LocalDirectory", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        Check(directory == Path.Combine(Path.GetDirectoryName(Window.Assembly.Location)!, "Data"),
            "The production directory is Data next to the plugin DLL, not the config or game save directory.");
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
        original.SetPreferredRoute("item:panel", "recipe/demo/press");
        original.ToggleFavoriteMaterial("item:favorite");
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
        config.Bind("Bookmarks", "Entries", "").Value = payload + "|I:item%3Amissing:旧物品:旧模组";
        const string ignoredText = "nei3|P:0:0|E:0::item%3Aignored:1:0:::";
        File.WriteAllText(storage.LegacyText, ignoredText);

        var window = Open(storage, storage.OpenConfig());
        string json = File.ReadAllText(storage.Bookmarks);
        var root = JObject.Parse(json);
        Check(Snapshot(window) == payload && BookmarkBook.FromJson(json).PreferredRoute("item:panel") == "recipe/demo/press" &&
            BookmarkBook.FavoritesFromJson(File.ReadAllText(storage.Favorites)).SequenceEqual(["item:favorite"]) &&
            root["favorites"] == null && root["favoriteRoutes"] == null,
            "Migration and JSON reload preserve recipe settings and requirements; item favorites move to favorites.json and routes become internal preferred routes.");
        var entries = (JArray)root["entries"]!;
        var members = (JArray)entries[1]["group"]!;
        Check(json.Contains("\n  \"entries\": [") && json.Contains("独立页") && !json.Contains("%E7") &&
            root["savedItems"] == null && !json.Contains("旧物品") && !json.Contains("旧模组") &&
            (int?)root["format"] == 4 && root["groups"] == null && entries.Count == 3 && members.Count == 3 &&
            (string?)root["preferredRoutes"]?["item:panel"] == "recipe/demo/press" &&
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
            Snapshot(Open(storage, storage.OpenConfig())) == Snapshot(window) && File.ReadAllText(storage.LegacyText) == ignoredText &&
            !File.Exists(storage.Favorites),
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
        Check(Snapshot(window).Contains("|G:0:stable:2|") && (int?)saved["format"] == 4 && saved["savedItems"] == null &&
            saved["favorites"] == null && saved["favoriteRoutes"] == null && saved["preferredRoutes"] != null &&
            (string?)saved["entries"]?[0]?["uuid"] == "stable" && (int?)saved["entries"]?[0]?["group"]?[1]?["quantity"] == 3,
            "Startup converts existing JSON before any edit, preserving the group UUID, settings and members.");

        string current = saved.ToString(Newtonsoft.Json.Formatting.None);
        File.WriteAllText(storage.Bookmarks, current);
        Check(Snapshot(Open(storage, storage.OpenConfig())) == Snapshot(window) && File.ReadAllText(storage.Bookmarks) == current,
            "An already converted file is not rewritten on a subsequent startup.");
    }

    private static void ResolvesNamesFromLiveCatalog()
    {
        using var storage = new TestDirectory();
        Directory.CreateDirectory(storage.Patterns);
        File.WriteAllText(storage.Bookmarks, """
            {"format":2,"pages":[{"name":"0","display":{}}],"entries":[
              {"page":"0","id":"item:widget","quantity":7},
              {"page":"0","id":"recipe/demo/press","quantity":2,"recipe":{"product":"item:widget"}}],
             "favorites":[],"favoriteRoutes":{},"savedItems":{"item:widget":{"name":"Stale name","source":"Old source"}}}
            """);
        var config = storage.OpenConfig(false);
        var window = Open(storage, config);
        var catalog = new Catalog();
        FieldInfo Field(string name) => Window.GetField(name, Instance)!;
        Field("_catalog").SetValue(window, catalog);
        var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Field("_plugin").FieldType);
        var language = config.Bind("test", "language", "en");
        plugin.GetType().GetField("_language", Instance)!.SetValue(plugin, language);
        Field("_plugin").SetValue(window, plugin);
        object book = Field("_book").GetValue(window)!;
        var rows = (System.Collections.IList)book.GetType().GetField("Entries", Instance)!.GetValue(book)!;
        string Title(int index, bool missing)
        {
            var cells = (System.Collections.IEnumerable)Window.GetMethod("CellsForBookmark", Instance)!.Invoke(window, [rows[index], true, false])!;
            var cell = cells.Cast<object>().Single();
            object? Value(string name) => cell.GetType().GetProperty(name, Instance)!.GetValue(cell);
            string id = (string)Value("Id")!;
            Check(id == "item:widget" && Equals(Value("IsMissingItem"), missing), "Keep the exact product ID across catalog changes.");
            if (missing) Check(((string)Value("Details")!).Contains(id), "Report the unavailable item's ID.");
            catalog.TryGetItem(id, out var item);
            return (string)Window.GetMethod("BookmarkItemTitle", Instance)!.Invoke(window, [cell, item])!;
        }

        string saved = File.ReadAllText(storage.Bookmarks);
        Check(!saved.Contains("savedItems") && Title(0, true) == "Unknown item" && Title(1, true) == "Unknown item",
            "Orphan items and recipe products use a placeholder, not an old translation.");
        language.Value = "zh-CN";
        Check(Title(0, true) == "未知物品", "Localize the missing item placeholder.");
        var recipe = new NotEnoughItems.Recipe("press", "test", [], [new RecipeOutput("widget", displayName: "Provider label")], source: "demo");
        catalog.RegisterRecipe(recipe);
        Check(Title(0, true) == "未知物品" && Title(1, false) == "Provider label",
            "An active provider recipe can supply its own output label without a separate catalog item.");
        catalog.ClearSource("demo");
        catalog.RegisterItem(new CatalogItem("widget", "Current widget", source: "demo"));
        Check(Title(0, false) == "Current widget" && Title(1, false) == "Current widget",
            "A restored product uses its current catalog name even before the recipe returns.");
        catalog.RegisterRecipe(recipe);
        catalog.RegisterItem(new CatalogItem("widget", "新名称", source: "demo"));
        Check(Title(0, false) == "新名称" && Title(1, false) == "新名称", "Prefer the live catalog name over a recipe label after a change.");
        Toggle(window, "item:extra");
        string updated = File.ReadAllText(storage.Bookmarks);
        Check(!updated.Contains("savedItems") && !updated.Contains("新名称") && !updated.Contains("Stale name") &&
            !Snapshot(window).Contains("|I:"), "Saving with live catalog data must not recreate the presentation cache.");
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
        internal string Patterns => Path.Combine(_root.FullName, "Data");
        internal string LegacyPatterns => Path.Combine(_root.FullName, "Patterns");
        internal string Bookmarks => Path.Combine(Patterns, "bookmarks.json");
        internal string Favorites => Path.Combine(Patterns, "favorites.json");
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
